#!/bin/bash
# Prepara o servidor do Racha num Ubuntu LTS novo. Na criação da máquina, cole este arquivo inteiro
# no campo "Custom data" (no Azure, aba Advanced): ele roda sozinho, uma vez, na primeira vez que
# ela liga, e leva uns 5 minutos. Não tem nenhum segredo. Depois, o que falta é preenchido com
# "sudo racha-config". O passo a passo está em deploy/README.md.
#
# O andamento fica em /var/log/cloud-init-output.log. Pode rodar de novo sem estragar nada.
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive

echo "== pacotes"
apt-get update -q
apt-get upgrade -yq
apt-get install -yq ca-certificates curl gnupg jq ufw unattended-upgrades

echo "== Docker, do repositório oficial"
# A chave do repositório é conferida pela impressão digital publicada na documentação do Docker
install -m 0755 -d /etc/apt/keyrings
curl -fsSL --retry 5 https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
chmod a+r /etc/apt/keyrings/docker.asc
fingerprints=$(gpg --show-keys --with-colons /etc/apt/keyrings/docker.asc)
grep -q '^fpr:.*:9DC858229FC7DD38854AE2D88D81803C0EBFCD88:$' <<<"$fingerprints"
# shellcheck source=/dev/null
codename=$(. /etc/os-release && echo "$VERSION_CODENAME")
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $codename stable" \
    >/etc/apt/sources.list.d/docker.list
# live-restore: atualizar o Docker não derruba o site. Os logs dos containers têm tamanho máximo
install -d /etc/docker
cat >/etc/docker/daemon.json <<'JSON'
{
  "live-restore": true,
  "log-driver": "json-file",
  "log-opts": { "max-size": "10m", "max-file": "3" }
}
JSON
apt-get update -q
apt-get install -yq docker-ce docker-ce-cli containerd.io docker-compose-plugin
systemctl enable --now docker

echo "== memória extra no disco (2 GB), porque a máquina tem 1 GB"
if [ ! -e /swapfile ]; then
    fallocate -l 2G /swapfile
    chmod 600 /swapfile
    mkswap /swapfile
fi
grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >>/etc/fstab
swapon -a
echo 'vm.swappiness = 10' >/etc/sysctl.d/90-racha.conf
sysctl -q -p /etc/sysctl.d/90-racha.conf

echo "== SSH só com chave, sem root"
# O primeiro valor lido vale, e os arquivos entram em ordem: o 10 vem antes do 50 do cloud-init
cat >/etc/ssh/sshd_config.d/10-racha.conf <<'CONF'
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
X11Forwarding no
CONF
# O Ubuntu só cria esta pasta no primeiro acesso por SSH, e a conferência precisa dela
install -d -m 755 /run/sshd
sshd -t
systemctl try-reload-or-restart ssh

echo "== firewall"
# As portas publicadas pelo Docker passam por fora do ufw; só o Caddy publica (80 e 443)
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp
ufw allow 80/tcp
ufw allow 443/tcp
ufw allow 443/udp
ufw --force enable

echo "== atualizações automáticas"
# Além das correções de segurança do Ubuntu, as do Docker. Se precisar reiniciar, às 7h30 UTC
# (4h30 de Brasília), depois da cópia de segurança das 3h; os containers voltam sozinhos
cat >/etc/apt/apt.conf.d/52racha <<'CONF'
Unattended-Upgrade::Allowed-Origins { "Docker:${distro_codename}"; };
Unattended-Upgrade::Automatic-Reboot "true";
Unattended-Upgrade::Automatic-Reboot-Time "07:30";
Unattended-Upgrade::Remove-Unused-Kernel-Packages "true";
CONF
cat >/etc/apt/apt.conf.d/20auto-upgrades <<'CONF'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
APT::Periodic::AutocleanInterval "7";
CONF

echo "== usuário de deploy"
# O GitHub entra como "deploy", que não tem senha, não está no grupo docker e só consegue rodar
# um comando: publicar um commit (racha-deploy). Quem roubasse a chave dele não teria um terminal.
id deploy >/dev/null 2>&1 || adduser --disabled-password --gecos "" deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
echo 'deploy ALL=(root) NOPASSWD: /usr/local/sbin/racha-deploy' >/etc/sudoers.d/racha-deploy
chmod 440 /etc/sudoers.d/racha-deploy
visudo -cqf /etc/sudoers.d/racha-deploy
install -d -m 700 /opt/racha

cat >/usr/local/sbin/racha-deploy <<'SCRIPT'
#!/bin/bash
# racha-deploy "deploy <commit>": publica no servidor as imagens de um commit da main. O pedido só
# diz qual commit; o docker-compose.yml vem de dentro da imagem racha-backup daquele commit.
set -euo pipefail
umask 077

if ! [[ ${1:-} =~ ^deploy\ ([0-9a-f]{40})$ ]]; then
    echo "uso: deploy <hash completo do commit>" >&2
    exit 64
fi
commit=${BASH_REMATCH[1]}

cd /opt/racha
[ -e .env ] || { echo "falta configurar o servidor: sudo racha-config" >&2; exit 1; }
exec 9>.lock
flock -w 600 9

owner=$(sed -n 's/^GHCR_OWNER=//p' .env)
domain=$(sed -n 's/^DOMAIN=//p' .env)
image="ghcr.io/$owner/racha-backup:$commit"
docker pull --quiet "$image"
docker run --rm --network none --entrypoint cat "$image" /deploy/docker-compose.yml >docker-compose.new.yml
IMAGE_TAG=$commit docker compose --file docker-compose.new.yml config --quiet
IMAGE_TAG=$commit docker compose --file docker-compose.new.yml pull --quiet

# A versão fica no .env: qualquer comando rodado à mão depois usa a mesma
grep -v '^IMAGE_TAG=' .env >.env.new
echo "IMAGE_TAG=$commit" >>.env.new
mv .env.new .env
mv docker-compose.new.yml docker-compose.yml
docker compose up --detach --quiet-pull --remove-orphans

for _ in $(seq 60); do
    if curl --silent --fail --max-time 5 --resolve "$domain:443:127.0.0.1" "https://$domain/api/health" >/dev/null; then
        docker image prune --all --force --filter until=168h >/dev/null
        echo "no ar: $commit"
        exit 0
    fi
    sleep 2
done
echo "o site não respondeu em 2 minutos depois do deploy de $commit" >&2
docker compose ps --all >&2
exit 1
SCRIPT
chmod 755 /usr/local/sbin/racha-deploy

cat >/usr/local/sbin/racha-config <<'SCRIPT'
#!/bin/bash
# sudo racha-config: pergunta o que falta para o site funcionar e grava em /opt/racha/.env. As
# chaves do próprio app são sorteadas aqui. Pode rodar de novo: Enter mantém o valor que já existe.
set -euo pipefail
umask 077
[ "$(id -u)" = 0 ] || { echo "rode com sudo" >&2; exit 1; }
file=/opt/racha/.env
touch "$file"

current() { sed -n "s/^$1=//p" "$file"; }
save() {
    grep -v "^$1=" "$file" >"$file.new" || true
    printf '%s=%s\n' "$1" "$2" >>"$file.new"
    mv "$file.new" "$file"
}
# ask NOME "pergunta" formato [secreto|opcional...]
ask() {
    local name=$1 question=$2 format=$3 options=" ${*:4} " old value hint=""
    old=$(current "$name")
    if [ -n "$old" ]; then
        if [[ $options == *" secreto "* ]]; then hint=" [já preenchida]"; else hint=" [$old]"; fi
    elif [[ $options == *" opcional "* ]]; then
        hint=" [Enter para deixar para depois]"
    fi
    while :; do
        if [[ $options == *" secreto "* ]]; then
            IFS= read -rsp "$question$hint: " value
            echo
        else
            IFS= read -rp "$question$hint: " value
        fi
        if [ -z "$value" ]; then
            [ -n "$old" ] || [[ $options == *" opcional "* ]] || { echo "  este não pode ficar vazio"; continue; }
            return 0
        fi
        if [[ $value =~ ^($format)$ ]]; then
            save "$name" "$value"
            return 0
        fi
        echo "  isso não parece certo; confira e cole de novo"
    done
}
generate() { [ -n "$(current "$1")" ] || save "$1" "$2"; }

generate POSTGRES_PASSWORD "$(openssl rand -hex 32)"
generate INVITE_KEY "$(openssl rand -base64 48)"
generate PIX_KEY "$(openssl rand -base64 32)"

echo "Os campos secretos não aparecem na tela enquanto você cola."
ask DOMAIN "Domínio do site (ex.: racha.dev)" '[a-z0-9-]+(\.[a-z0-9-]+)+'
ask GHCR_OWNER "Seu usuário do GitHub, em minúsculas" '[a-z0-9-]+'
ask RESEND_KEY "Chave do Resend (re_...)" 're_[A-Za-z0-9_]+' secreto
ask GOOGLE_CLIENT_ID "ID do cliente do Google (...apps.googleusercontent.com)" '[a-z0-9-]+\.apps\.googleusercontent\.com' opcional
ask GOOGLE_CLIENT_SECRET "Chave secreta do cliente do Google" '[A-Za-z0-9_-]+' secreto opcional
ask BACKUP_REGION "Região do bucket no Backblaze (ex.: us-east-005)" '[a-z0-9-]+'
ask BACKUP_BUCKET "Nome do bucket" '[A-Za-z0-9-]+'
ask BACKUP_KEY_ID "keyID da chave que só grava" '[A-Za-z0-9]+'
ask BACKUP_KEY "applicationKey da chave que só grava" '[A-Za-z0-9/+=_-]+' secreto
ask BACKUP_AGE_RECIPIENT "Chave PÚBLICA do age (age1...)" 'age1[a-z0-9]+'
ask HEALTHCHECK_URL "Endereço do sinal no Healthchecks (https://hc-ping.com/...)" 'https://[A-Za-z0-9./_-]+'

keys=/home/deploy/.ssh/authorized_keys
echo "Chave pública do deploy, a linha inteira do arquivo racha-deploy.pub"
while :; do
    IFS= read -rp "(ssh-ed25519 ...)$([ -s "$keys" ] && echo ' [já preenchida]'): " value
    [ -n "$value" ] || { [ -s "$keys" ] && break; echo "  este não pode ficar vazio"; continue; }
    if [[ $value =~ ^ssh-ed25519\ [A-Za-z0-9+/=]+(\ [A-Za-z0-9@._-]+)?$ ]] && ssh-keygen -lf - <<<"$value" >/dev/null 2>&1; then
        # "restrict" tira terminal, túneis e o resto; o comando do pedido vira só um argumento
        # shellcheck disable=SC2016 # quem expande a variável é o SSH, a cada pedido
        printf 'restrict,command="sudo /usr/local/sbin/racha-deploy \\"$SSH_ORIGINAL_COMMAND\\"" %s\n' "$value" >"$keys"
        chown deploy:deploy "$keys"
        break
    fi
    echo "  isso não parece uma chave pública ed25519"
done

echo
echo "Pronto. Guarde uma cópia de tudo no Bitwarden, na nota \"Racha · Servidor (.env)\":"
echo "    sudo cat /opt/racha/.env"
echo "Sem a PIX_KEY, as chaves Pix guardadas no banco não abrem, nem com uma cópia de segurança."
SCRIPT
chmod 755 /usr/local/sbin/racha-config

touch /opt/racha/.setup-ok
echo "== servidor pronto; agora: sudo racha-config"
