#!/usr/bin/env bash
# Confere os registros do Caddy: sobe a imagem do site, faz pedidos com códigos e procura esses
# códigos, e o IP de quem pediu, onde não podem estar. Testa também com a API fora do ar e com ela
# caindo no meio da resposta, porque as falhas têm registro próprio. Roda no CI.
#   uso: frontend/scripts/check-logs.sh <imagem> [Caddyfile, para testar um diferente do da imagem]
set -euo pipefail

image=$1
name=racha-logs-$$
trap 'docker rm --force "$name-web" "$name-api" >/dev/null 2>&1; docker network rm "$name" >/dev/null 2>&1' EXIT

docker network create "$name" >/dev/null
docker run --detach --name "$name-web" --network "$name" --memory 128m --env SITE_ADDRESS=http://localhost:8080 \
    ${2:+--volume "$(realpath "$2"):/etc/caddy/Caddyfile:ro"} --publish 127.0.0.1::8080 "$image" >/dev/null
port=$(docker port "$name-web" 8080)
site=http://localhost:${port##*:}

# ask STATUS CAMINHO: um pedido, com a resposta esperada
ask() {
    local status
    status=$(curl --silent --max-time 10 --output /dev/null --write-out '%{http_code}' --header "Referer: $site/r/SEGREDO" "$site$2") || true
    [ "$status" = "$1" ] || { echo "FALHOU: $2 respondeu $status, e não $1" >&2; docker logs "$name-web" >&2; exit 1; }
}

curl --silent --retry 20 --retry-delay 1 --retry-all-errors --output /dev/null "$site/"
ask 200 /c/SEGREDO
ask 200 /r/SEGREDO
ask 200 '/?utm_source=SEGREDO'
# Um robô que pede pelo IP, e não pelo endereço do site
curl --silent --max-time 10 --output /dev/null --header 'Host: 192.0.2.1' "$site/c/SEGREDO?outro=SEGREDO"
# Sem a API na rede, como num deploy
ask 502 /api/invites/SEGREDO
ask 502 /api/links/SEGREDO/pix/1
ask 502 '/api/auth/google/callback?code=SEGREDO&state=SEGREDO'
# Uma "API" que promete 1000 bytes e desliga antes
docker run --detach --name "$name-api" --network "$name" --network-alias api --memory 32m --entrypoint sh "$image" -c \
    'while true; do printf "HTTP/1.1 200 OK\r\nContent-Length: 1000\r\nLocation: https://exemplo.com/?state=SEGREDO\r\n\r\n..." | nc -l -p 8000; done' >/dev/null
sleep 2
ask 200 /api/links/SEGREDO
sleep 1

ip=$(docker network inspect "$name" --format '{{(index .IPAM.Config 0).Gateway}}')
logs=$(docker logs "$name-web" 2>&1)
full=$(docker exec "$name-web" sh -c 'cat /logs/completo/*.log')
masked=$(docker exec "$name-web" sh -c 'cat /logs/mascarado/*.log')

failed=0
# check "o que se espera" yes|no "texto procurado" "onde"
check() {
    local found=no
    if grep --quiet --fixed-strings -- "$3" <<<"$4"; then found=yes; fi
    if [ "$found" = "$2" ]; then echo "ok: $1"; else echo "FALHOU: $1" >&2; failed=1; fi
}
check "a saída do container não tem códigos" no SEGREDO "$logs"
check "a saída do container não tem o IP" no "\"$ip\"" "$logs"
check "o registro completo não tem códigos" no SEGREDO "$full"
check "o registro completo tem o IP" yes "\"$ip\"" "$full"
check "o registro completo tem as falhas" yes http.log.error.racha "$full"
check "o registro completo tem as respostas cortadas" yes http.handlers.reverse_proxy "$full"
check "o registro mascarado não tem códigos" no SEGREDO "$masked"
check "o registro mascarado não tem o IP" no "\"$ip\"" "$masked"
check "o registro mascarado tem os pedidos" yes '"uri":"/c/codigo"' "$masked"
exit "$failed"
