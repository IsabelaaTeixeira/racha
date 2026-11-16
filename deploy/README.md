# Deploy

O deploy é automático: a cada merge na `main`, o GitHub Actions publica as imagens no GHCR, copia `docker-compose.yml` para o servidor e sobe a nova versão por SSH. Esta página descreve a preparação do servidor, feita uma vez só.

## 1. Servidor e domínio

1. Crie uma VPS com Ubuntu LTS (1 vCPU e 1 GB de RAM bastam para começar).
2. No seu provedor de DNS, crie um registro `A` apontando o domínio (ou subdomínio) para o IP da VPS.

## 2. Acesso seguro

1. Crie um usuário para administrar (`adduser voce && usermod -aG sudo voce`) e entre com chave SSH.
2. Em `/etc/ssh/sshd_config`, defina `PasswordAuthentication no` e `PermitRootLogin no`, e reinicie o SSH.
3. Firewall:

   ```bash
   sudo ufw allow OpenSSH
   sudo ufw allow 80/tcp
   sudo ufw allow 443/tcp
   sudo ufw allow 443/udp
   sudo ufw enable
   ```

   Atenção: portas publicadas pelo Docker (`ports:` no compose) passam por fora do ufw. Por isso só o Caddy publica portas; o banco e a API ficam apenas na rede interna do Docker.

## 3. Docker e usuário de deploy

1. Instale o Docker Engine pelo [repositório oficial](https://docs.docker.com/engine/install/ubuntu/), que já traz o plugin `docker compose`.
2. Crie um usuário só para o deploy e coloque-o no grupo `docker`:

   ```bash
   sudo adduser --disabled-password deploy
   sudo usermod -aG docker deploy
   ```

   Estar no grupo `docker` equivale a ter acesso de root na máquina. Por isso esse usuário não deve ser usado para mais nada.

3. Como `deploy`, crie a pasta e o arquivo de configuração:

   ```bash
   mkdir ~/racha && cd ~/racha
   # copie o conteúdo de deploy/.env.example para .env e preencha
   chmod 600 .env
   ```

## 4. Chave SSH do GitHub Actions

Na sua máquina:

```bash
ssh-keygen -t ed25519 -f racha-deploy -N "" -C "github-actions-deploy"
ssh-keyscan -t ed25519 SEU_DOMINIO_OU_IP > known_hosts_vps
```

- Adicione o conteúdo de `racha-deploy.pub` em `/home/deploy/.ssh/authorized_keys` no servidor.
- No GitHub, em *Settings → Secrets and variables → Actions*, crie os **secrets** `VPS_HOST`, `VPS_USER` (`deploy`), `VPS_SSH_KEY` (conteúdo de `racha-deploy`, a chave privada) e `VPS_KNOWN_HOSTS` (conteúdo de `known_hosts_vps`). Depois apague esses dois arquivos da sua máquina.
- Crie também a **variável** `DEPLOY_ENABLED` com o valor `true`. Sem ela, o job de deploy é pulado.

## 5. Acesso às imagens

As imagens do GHCR nascem privadas. Escolha uma das opções:

- Torne os pacotes `racha-api` e `racha-web` públicos (*GitHub → Packages → Package settings*). Para um projeto de código aberto, é o mais simples.
- Ou, no servidor, como `deploy`: `docker login ghcr.io` com um token que tenha só a permissão `read:packages`.

## Voltar para uma versão anterior

Cada imagem é marcada com o hash do commit. No servidor:

```bash
cd ~/racha
IMAGE_TAG=<hash-do-commit-anterior> docker compose up -d
```
