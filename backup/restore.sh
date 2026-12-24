#!/bin/sh
# Restaura uma cópia: baixa, abre com a chave privada, monta num banco novo, junta a lista das
# contas excluídas e só então troca pelo banco atual, que é guardado com outro nome. Pede as chaves
# no terminal e não grava nenhuma. A API precisa estar parada.
set -eu
set -o pipefail
umask 077
. /app/lib.sh

# ask VARIAVEL "pergunta": lê do terminal sem mostrar, a não ser que a variável já venha definida
ask() {
    eval "[ -z \"\${$1:-}\" ]" || return 0
    [ -t 0 ] || die "defina $1, ou rode num terminal"
    printf '%s: ' "$2" >&2
    stty -echo
    IFS= read -r "$1" || true
    stty echo
    echo >&2
}
trap 'stty echo 2>/dev/null || true' EXIT

# A chave do servidor só grava. Para ler, uma outra, que fica no gerenciador de senhas
BACKUP_KEY_ID=${RESTORE_KEY_ID:-}
BACKUP_KEY=${RESTORE_KEY:-}
ask BACKUP_KEY_ID "keyID da chave de leitura do Backblaze"
ask BACKUP_KEY "applicationKey da chave de leitura"
check_s3_settings

copies=$(s3_list banco) || die "não deu para listar as cópias: confira a chave de leitura e o bucket"
copies=$(printf '%s\n' "$copies" | grep -E '^[0-9]{8}T[0-9]{6}Z-[0-9a-f]{16}\.dump\.age$') || die "o bucket não tem nenhuma cópia"
if [ "${1:-}" = "--list" ]; then
    printf '%s\n' "$copies"
    exit 0
fi
copy=${1:-$(printf '%s\n' "$copies" | tail -n 1)}
printf '%s\n' "$copies" | grep -Fx -- "$copy" >/dev/null || die "não existe a cópia $copy (veja a lista com: restore --list)"

require PGHOST PGUSER PGDATABASE PGPASSWORD
query() { psql --no-psqlrc --quiet --tuples-only --no-align --set ON_ERROR_STOP=1 "$@"; }
# Só conta quem continua conectado: a verificação de saúde do banco entra e sai a cada poucos segundos
tries=5
while :; do
    others=$(query --dbname=postgres --set "name=$PGDATABASE" <<'SQL'
select count(*) from pg_stat_activity where datname = :'name' and backend_type = 'client backend';
SQL
    )
    [ "$others" != 0 ] || break
    tries=$((tries - 1))
    [ "$tries" -gt 0 ] || die "o banco está em uso ($others conexões): pare a API e o backup antes (docker compose stop api backup)"
    sleep 1
done

ask AGE_IDENTITY "chave privada do age (AGE-SECRET-KEY-...)"

rm -rf /tmp/racha-restore.*
work=$(mktemp -d /tmp/racha-restore.XXXXXX)
fresh="${PGDATABASE}_restaurado"
trap 'stty echo 2>/dev/null || true; rm -rf "$work"; dropdb --if-exists --force --maintenance-db=postgres "$fresh" 2>/dev/null || true' EXIT
trap 'exit 143' TERM INT

log "baixando a cópia $copy"
s3 "/banco/$copy" --output "$work/racha.dump.age" || die "não deu para baixar a cópia"
printf '%s\n' "$AGE_IDENTITY" | age --decrypt --identity - --output "$work/racha.dump" "$work/racha.dump.age" ||
    die "a chave privada não abre esta cópia"
unset AGE_IDENTITY

log "montando a cópia num banco novo"
dropdb --if-exists --force --maintenance-db=postgres "$fresh"
createdb --maintenance-db=postgres --template=template0 "$fresh"
pg_restore --exit-on-error --no-owner --dbname="$fresh" "$work/racha.dump"

# As contas excluídas depois da cópia: a lista guardada fora do servidor e, se o banco atual ainda
# abrir, a dele, que pode ter alguma que o envio não alcançou. O passo de banco da API
# (--migrate) exclui de novo as que voltaram, antes de o site voltar.
log "juntando a lista das contas excluídas"
s3_list excluidas >"$work/names" || die "não deu para ler a lista das contas excluídas"
sed -nE 's/^([0-9]{4})([0-9]{2})([0-9]{2})T([0-9]{2})([0-9]{2})([0-9]{2})Z_([0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12})$/\7\t\1-\2-\3 \4:\5:\6+00\tnow/p' \
    "$work/names" >"$work/deleted"
[ "$(wc -l <"$work/names")" = "$(wc -l <"$work/deleted")" ] || die "a lista das contas excluídas tem um nome inesperado"
if query --command "copy (select user_id, deleted_at, archived_at from deleted_accounts) to stdout" >"$work/current" 2>/dev/null; then
    cat "$work/current" >>"$work/deleted"
else
    log "o banco atual não tem a lista das contas excluídas; vale só a de fora do servidor"
fi
query --dbname="$fresh" >/dev/null <<SQL
begin;
create temporary table incoming (user_id uuid not null, deleted_at timestamptz not null, archived_at timestamptz) on commit drop;
\copy incoming from '$work/deleted'
insert into deleted_accounts (user_id, deleted_at, archived_at)
select user_id, min(deleted_at), min(archived_at) from incoming group by user_id
on conflict (user_id) do update set archived_at = coalesce(deleted_accounts.archived_at, excluded.archived_at);
commit;
SQL

kept="${PGDATABASE}_antes_$(date -u +%Y%m%d%H%M%S)"
query --dbname=postgres --set "name=$PGDATABASE" --set "kept=$kept" --set "fresh=$fresh" <<'SQL'
begin;
alter database :"name" rename to :"kept";
alter database :"fresh" rename to :"name";
commit;
SQL

log "pronto: $(query --command 'select count(*) from users') contas na cópia $copy; $(query --command 'select count(*) from users u join deleted_accounts d on d.user_id = u.id') delas foram excluídas depois e saem no próximo passo"
log "o banco de antes ficou guardado como $kept"
log "agora rode o passo de banco (docker compose run --rm migrate) e só depois suba o site"
