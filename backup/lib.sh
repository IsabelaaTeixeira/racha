# shellcheck shell=sh
# O que a cópia e a restauração têm em comum. Entra com ". /app/lib.sh".

log() { echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) $*" >&2; }

die() {
    log "ERRO: $*"
    exit 1
}

# require VARIAVEL...: para se alguma estiver vazia, sem mostrar o valor de nenhuma
require() {
    for name in "$@"; do
        eval "value=\${$name:-}"
        [ -n "$value" ] || die "defina $name"
    done
}

# As chaves do Backblaze só têm letras, números, "/", "+", "=", "-" e "_". Conferir impede que
# aspas ou uma quebra de linha mudem a configuração passada ao curl.
check_s3_settings() {
    require BACKUP_ENDPOINT BACKUP_REGION BACKUP_BUCKET BACKUP_KEY_ID BACKUP_KEY
    case "$BACKUP_KEY_ID$BACKUP_KEY" in
    *[!A-Za-z0-9/+=_-]*) die "a chave do Backblaze tem um caractere inesperado" ;;
    esac
}

# Sem os avisos do Postgres (como "o banco não existe, pulando"), só os erros
export PGOPTIONS="-c client_min_messages=warning"

# s3 CAMINHO [opções do curl]: um pedido assinado. A chave vai pela entrada padrão, e não pela
# linha de comando, que outros processos do servidor enxergam. A chave em si não sai daqui: o
# pedido leva só a assinatura.
s3() {
    path=$1
    shift
    printf 'user = "%s:%s"\n' "$BACKUP_KEY_ID" "$BACKUP_KEY" |
        curl --config - --silent --show-error --fail --connect-timeout 10 --max-time 900 \
            --aws-sigv4 "aws:amz:$BACKUP_REGION:s3" "$@" "$BACKUP_ENDPOINT/$BACKUP_BUCKET$path"
}

# s3_list PASTA: os nomes dos arquivos da pasta, em ordem. Cada resposta traz no máximo 1.000 e,
# se houver mais, um marcador para pedir a próxima. Os nomes que o app cria só têm letras,
# números, "_", "-" e "."; qualquer outro é ignorado.
s3_list() {
    token=""
    while :; do
        page=$(s3 "" --get --data-urlencode "list-type=2" --data-urlencode "prefix=$1/" \
            ${token:+--data-urlencode "continuation-token=$token"}) || return 1
        page=$(printf '%s' "$page" | tr '<' '\n')
        printf '%s\n' "$page" | sed -nE "s|^Key>$1/([A-Za-z0-9_.-]+)\$|\1|p"
        token=$(printf '%s\n' "$page" | sed -n 's|^NextContinuationToken>||p')
        [ -n "$token" ] || return 0
    done
}

# Os totais de cada tabela, para comparar o banco com a cópia. As três tabelas de login ficam
# fora da cópia: só o nome delas entra.
TOTALS_SQL="
select case
    when tablename in ('sessions', 'login_links', 'login_code_failures')
    then format('select %L, %L', tablename, 'sem os dados')
    else format('select %L, count(*)::text from %I.%I', tablename, schemaname, tablename)
  end
from pg_tables where schemaname = 'public' order by tablename \gexec"
