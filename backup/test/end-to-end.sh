#!/usr/bin/env bash
# O caminho inteiro, com a API, o Postgres e um servidor S3 de verdade: copia, exclui uma conta,
# perde o banco, restaura e confere que só a conta excluída não voltou. Roda no CI e com
# "make backup-test". Não usa nada de fora nem mexe no banco de desenvolvimento.
set -euo pipefail
cd "$(dirname "$0")"

compose() { docker compose --progress quiet "$@"; }
trap 'compose down --volumes --timeout 1' EXIT

step() { echo "== $*"; }
fail() {
    echo "FALHOU: $*" >&2
    compose logs --tail 40 >&2
    exit 1
}
# check "o que se espera" valor_esperado valor
check() { [ "$2" = "$3" ] || fail "$1 (esperado: '$2'; veio: '$3')"; echo "   ok: $1"; }
sql() { compose exec -T db psql -U racha -d "${DB:-racha}" -tAc "$1"; }
inside() { compose exec -T ping "$@"; }
# O S3 com as mesmas funções da imagem
s3() { inside sh -c "set -o pipefail; . /app/lib.sh; $1"; }
# request QUEM MÉTODO CAMINHO [json]: um pedido do navegador de uma pessoa, com os cookies dela
request() {
    inside curl --silent --show-error --fail --max-time 15 --cookie "/tmp/$1" --cookie-jar "/tmp/$1" \
        --header "X-Racha: 1" --header "Content-Type: application/json" --request "$2" ${4:+--data "$4"} "http://api:8000/api$3"
}
# Entra pelo link que o modo de desenvolvimento escreve no log, e dá o nome
sign_in() {
    request "$1" POST /auth/email/link "{\"email\":\"$1@exemplo.com\"}" >/dev/null
    local token
    token=$(compose logs --no-log-prefix api | grep -oE '#t=[A-Za-z0-9_-]+' | tail -n 1 | cut -c4-)
    request "$1" POST /auth/email/verify "{\"token\":\"$token\"}" >/dev/null
    request "$1" PATCH /me "{\"name\":\"$1\"}" >/dev/null
}
# eventually "o que se espera" comando...: até 30 segundos
eventually() {
    local what=$1
    shift
    for _ in $(seq 60); do
        if "$@" >/dev/null 2>&1; then
            echo "   ok: $what"
            return
        fi
        sleep 0.5
    done
    fail "$what"
}
refuses() {
    local what=$1 reason=$2 output
    shift 2
    if output=$("$@" 2>&1); then fail "$what (deveria ter recusado)"; fi
    grep -q "$reason" <<<"$output" || fail "$what (recusou por outro motivo: $output)"
    echo "   ok: $what"
}

step "imagens"
compose down --volumes --timeout 1
if [ "${SKIP_BUILD:-}" != 1 ]; then compose build --quiet migrate backup; fi

step "chaves e servidores"
keys=$(docker run --rm --entrypoint age-keygen racha-backup:test 2>/dev/null)
AGE_IDENTITY=$(grep '^AGE-SECRET-KEY-' <<<"$keys")
BACKUP_AGE_RECIPIENT=$(sed -n 's/^# public key: //p' <<<"$keys")
export AGE_IDENTITY BACKUP_AGE_RECIPIENT RESTORE_KEY_ID=idfalso RESTORE_KEY=chavefalsa
compose up --detach --wait db s3 ping
s3 's3 "" --request PUT' >/dev/null
compose run --rm -T migrate
compose up --detach api
eventually "a API sobe" inside curl --silent --fail http://api:8000/api/health

step "um racha com duas contas"
sign_in Aline
sign_in Bia
group=$(request Aline POST /groups '{"name":"Bar do Zé","kind":"quick","people":["Caio"]}' | grep -oE '"id":"[0-9a-f-]{36}"' | head -n 1 | cut -d '"' -f 4)
invite=$(request Aline GET "/groups/$group/invite" | grep -oE '/c/[A-Za-z0-9_-]+' | cut -c4-)
request Bia POST "/invites/$invite/join" '{"name":"Bia"}' >/dev/null
bia=$(sql "select id from users where name = 'Bia'")
check "duas contas" 2 "$(sql 'select count(*) from users')"

step "a cópia"
compose run --rm -T backup backup
copy=$(s3 's3_list banco')
check "uma cópia guardada" 1 "$(wc -l <<<"$copy")"
check "criptografada com o age" "age-encryption.org/v1" "$(s3 "s3 /banco/$copy" | head -c 21)"
check "o banco temporário saiu" 0 "$(sql "select count(*) from pg_database where datname = 'racha_conferencia'")"
refuses "sem a chave certa do Backblaze, a cópia falha" "envio para o Backblaze falhou" \
    compose run --rm -T --env BACKUP_KEY=errada backup backup

# Uma regra que só funciona no banco original: a cópia sai, mas não restaura
sql "create function quebra() returns boolean language sql as 'select count(*) > 0 from users'" >/dev/null
sql "alter table members add constraint quebra check (quebra())" >/dev/null
refuses "uma cópia que não restaura não é guardada" "pg_restore: error" compose run --rm -T backup backup
sql "alter table members drop constraint quebra" >/dev/null
sql "drop function quebra" >/dev/null
check "continua só a primeira" "$copy" "$(s3 's3_list banco')"

step "uma conta excluída depois da cópia"
request Bia DELETE /me
check "o identificador saiu do servidor na hora" "$bia" "$(s3 's3_list excluidas' | cut -d _ -f 2)"
check "e o banco sabe disso" 1 "$(sql "select count(*) from deleted_accounts where user_id = '$bia' and archived_at is not null")"
# Mais de 1.000 exclusões: a lista vem em mais de uma página
compose exec -T s3 sh -c 'cd /tmp/racha-teste/excluidas && for i in $(seq 1 1004); do : >"20261201T000000Z_00000000-0000-4000-8000-$(printf %012d "$i")"; done'
check "a lista inteira, em páginas" 1005 "$(s3 's3_list excluidas' | wc -l)"

step "as recusas da restauração"
refuses "com a API no ar, não restaura" "o banco está em uso" compose run --rm -T restore
compose stop --timeout 5 api
refuses "com a chave privada errada, não restaura" "não abre esta cópia" \
    compose run --rm -T --env AGE_IDENTITY="$(docker run --rm --entrypoint age-keygen racha-backup:test 2>/dev/null | tail -n 1)" restore
check "e o banco continua como estava" 1 "$(sql 'select count(*) from users')"

step "o servidor se perde: banco novo e vazio"
compose rm --stop --force db >/dev/null
compose up --detach --wait db
# Uma conexão que logo sai, como a da verificação de saúde do banco, não impede a restauração
compose exec --detach db psql -U racha -d racha -c "select pg_sleep(3)"
compose run --rm -T restore
check "a cópia trouxe as duas contas" 2 "$(sql 'select count(*) from users')"
check "sem as sessões" 0 "$(sql 'select count(*) from sessions')"
check "o banco de antes ficou guardado" 1 "$(sql "select count(*) from pg_database where datname like 'racha_antes_%'")"
compose run --rm -T migrate
check "a conta excluída saiu antes de a API subir" Aline "$(sql 'select name from users')"
check "o nome dela ficou no racha, sem conta" 1 "$(sql "select count(*) from members where name = 'Bia' and user_id is null")"
check "a outra continua no racha dela" 1 "$(sql "select count(*) from members m join users u on u.id = m.user_id where u.name = 'Aline'")"

step "a cópia de todo dia"
signals() { compose logs --no-log-prefix ping | grep -c "$1" || true; }
BACKUP_KEY=errada compose up --detach backup
eventually "a falha avisa o Healthchecks" sh -c "docker compose logs --no-log-prefix ping | grep -q 'GET /sinal/fail '"
check "sem o sinal de sucesso" 0 "$(signals 'GET /sinal ')"
compose up --detach backup
eventually "a cópia certa manda o sinal" sh -c "docker compose logs --no-log-prefix ping | grep -q 'GET /sinal '"
check "mais uma cópia guardada" 2 "$(s3 's3_list banco' | wc -l)"
compose restart --timeout 5 backup
sleep 4
check "reiniciar não repete a cópia do dia" 2 "$(s3 's3_list banco' | wc -l)"

echo "Tudo certo."
