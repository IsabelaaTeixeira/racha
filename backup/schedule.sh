#!/bin/sh
# Uma cópia por dia, às 3h de Brasília (6h UTC). Depois de cada uma, um sinal para o
# Healthchecks.io, que manda um e-mail quando o sinal não chega. Se a cópia falhar, avisa na hora
# e tenta de novo a cada hora. Se o servidor estava desligado às 3h, copia assim que voltar.
set -eu
. /app/lib.sh

require HEALTHCHECK_URL
case "$HEALTHCHECK_URL" in
*[!A-Za-z0-9:/._-]*) die "HEALTHCHECK_URL tem um caractere inesperado" ;;
esac
STATE=/state/last-success
DAY=86400
DUE_AT=$((6 * 3600))

# O sinal não leva nada do app, só o endereço, que é secreto: vai pela entrada padrão, como a chave
ping() {
    printf 'url = "%s%s"\n' "$HEALTHCHECK_URL" "$1" |
        curl --config - --silent --show-error --fail --max-time 10 --retry 3 --output /dev/null ||
        log "o Healthchecks não recebeu o sinal"
}

trap 'exit 0' TERM INT

next_try=0
while :; do
    now=$(date +%s)
    due=$(((now - DUE_AT) / DAY * DAY + DUE_AT))
    last=$(cat "$STATE" 2>/dev/null || echo 0)
    if [ "$last" -lt "$due" ] && [ "$now" -ge "$next_try" ]; then
        # Em segundo plano, para um "docker stop" ser atendido na hora
        sh /app/backup.sh &
        copy=$!
        trap 'kill $copy 2>/dev/null; wait $copy; exit 0' TERM INT
        if wait $copy; then
            echo "$now" >"$STATE"
            ping ""
        else
            next_try=$((now + 3600))
            log "a cópia falhou; nova tentativa em uma hora"
            ping "/fail"
        fi
        trap 'exit 0' TERM INT
    fi
    sleep 60 &
    wait $! || true
done
