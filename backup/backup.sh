#!/bin/sh
# Uma cópia: exporta o banco, restaura num banco temporário para conferir, criptografa e manda
# para o Backblaze. Só termina bem se a cópia inteira deu certo.
set -eu
set -o pipefail
umask 077
. /app/lib.sh

require PGHOST PGUSER PGDATABASE PGPASSWORD BACKUP_AGE_RECIPIENT
check_s3_settings
case "$BACKUP_AGE_RECIPIENT" in
age1*) ;;
*) die "BACKUP_AGE_RECIPIENT precisa ser a chave pública do age (começa com age1), nunca a privada" ;;
esac

CHECK_DATABASE=racha_conferencia

# O que sobrou de uma cópia interrompida no meio (o container desligado, por exemplo)
rm -rf /tmp/racha-backup.*
work=$(mktemp -d /tmp/racha-backup.XXXXXX)
cleanup() {
    rm -rf "$work"
    dropdb --if-exists --force --maintenance-db=postgres "$CHECK_DATABASE" 2>/dev/null || true
}
trap cleanup EXIT
trap 'exit 143' TERM INT

# 1. Exporta. Os totais saem da mesma "fotografia" do banco que o pg_dump usa, então precisam
# bater com os da cópia mesmo se alguém lançar uma conta neste instante. Sessões, links de login e
# tentativas ficam fora: uma sessão encerrada não pode voltar a valer com uma cópia restaurada.
log "exportando o banco"
export DUMP="$work/racha.dump"
psql --no-psqlrc --quiet --tuples-only --no-align --set ON_ERROR_STOP=1 >"$work/before" <<SQL
begin isolation level repeatable read read only;
select pg_export_snapshot() as snapshot \gset
\setenv SNAPSHOT :snapshot
\! pg_dump --format=custom --snapshot="\$SNAPSHOT" --exclude-table-data=sessions --exclude-table-data=login_links --exclude-table-data=login_code_failures --file="\$DUMP" && touch "\$DUMP.ok"
$TOTALS_SQL
commit;
SQL
[ -e "$DUMP.ok" ] || die "o pg_dump falhou"
grep -q '^users|' "$work/before" || die "o banco não tem as tabelas do Racha"

# 2. Confere: a cópia precisa abrir inteira num banco vazio e ter os mesmos totais
log "conferindo a cópia num banco temporário"
dropdb --if-exists --force --maintenance-db=postgres "$CHECK_DATABASE"
createdb --maintenance-db=postgres --template=template0 "$CHECK_DATABASE"
pg_restore --exit-on-error --no-owner --dbname="$CHECK_DATABASE" "$DUMP"
echo "$TOTALS_SQL" | psql --no-psqlrc --quiet --tuples-only --no-align --set ON_ERROR_STOP=1 \
    --dbname="$CHECK_DATABASE" >"$work/after"
cmp -s "$work/before" "$work/after" || die "a cópia não tem os mesmos totais do banco"

# 3. Criptografa com a chave pública. A privada nunca passa pelo servidor: quem o invadir não
# consegue abrir as cópias.
age --recipient "$BACKUP_AGE_RECIPIENT" --output "$work/racha.dump.age" "$DUMP"

# 4. Manda. O final sorteado do nome impede que quem roube a chave do servidor (que só grava)
# adivinhe o nome de uma cópia para gravar outra por cima; por isso ele também não vai para o log.
stamp=$(date -u +%Y%m%dT%H%M%SZ)
name="$stamp-$(od -An -N8 -tx1 /dev/urandom | tr -d ' \n').dump.age"
sha256=$(sha256sum "$work/racha.dump.age" | cut -d ' ' -f 1)
md5=$(md5sum "$work/racha.dump.age" | cut -d ' ' -f 1)
etag=$(s3 "/banco/$name" --upload-file "$work/racha.dump.age" \
    --header "x-amz-content-sha256: $sha256" --output /dev/null --write-out '%header{etag}') ||
    die "o envio para o Backblaze falhou"
[ "$etag" = "\"$md5\"" ] || die "o arquivo que chegou ao Backblaze não é igual ao enviado"

log "cópia $stamp guardada ($(wc -c <"$work/racha.dump.age") bytes, $(sed -n 's/^users|//p' "$work/before") contas)"
