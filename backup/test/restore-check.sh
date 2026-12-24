#!/usr/bin/env bash
# O ensaio de restauração, a cada 3 meses ("make restore-check"): baixa a cópia mais nova de
# verdade, abre com a chave privada num banco descartável e mostra o que veio. Roda na máquina de
# quem administra. Tudo fica na memória e some no fim; o servidor e o banco de desenvolvimento não
# são tocados. As chaves são pedidas no terminal e não ficam gravadas.
set -euo pipefail
cd "$(dirname "$0")"

compose() { docker compose --progress quiet "$@"; }
trap 'compose down --volumes --timeout 1' EXIT

[ -n "${BACKUP_REGION:-}" ] || read -rp "Região do bucket (ex.: us-east-005): " BACKUP_REGION
[ -n "${BACKUP_BUCKET:-}" ] || read -rp "Nome do bucket: " BACKUP_BUCKET
export BACKUP_REGION BACKUP_BUCKET
export BACKUP_ENDPOINT=${BACKUP_ENDPOINT:-https://s3.$BACKUP_REGION.backblazeb2.com}

echo "Montando as imagens..."
compose build --quiet migrate backup
compose up --detach --wait db
compose run --rm restore
compose run --rm migrate

echo
echo "O que voltou:"
compose exec -T db psql -U racha -d racha <<'SQL'
select (select count(*) from users) as contas,
       (select count(*) from groups) as rachas,
       (select count(*) from expenses) as despesas,
       (select count(*) from payments) as pagamentos,
       (select max(day) from daily_visits) as ultimo_dia_de_visitas;
SQL
echo "Se os números fazem sentido, o ensaio passou. Anote a data; o próximo é daqui a 3 meses."
