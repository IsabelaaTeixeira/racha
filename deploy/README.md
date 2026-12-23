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

## 6. E-mail (Resend)

O link de login e os avisos (como "Sua chave Pix mudou") saem pelo [Resend](https://resend.com), no plano grátis: 3.000 e-mails por mês, no máximo 100 por dia. Sem a chave, a API não sobe em produção.

1. No Resend, adicione o domínio em *Domains* e crie no seu provedor de DNS os registros que ele mostrar: o DKIM (`TXT` em `resend._domainkey`) e o SPF e o `MX` do subdomínio `send`, que recebe as devoluções. Espere o domínio aparecer como verificado.
2. Crie também o registro DMARC, um `TXT` em `_dmarc`, com `v=DMARC1; p=quarantine`. Como só o Resend manda e-mail pelo domínio, assinado com o DKIM dele, um e-mail que se passe pelo Racha vai para o spam.
3. Em *API Keys*, crie uma chave com a permissão *Sending access*, restrita ao domínio. Ela só aparece uma vez: guarde-a no gerenciador de senhas e em `RESEND_KEY`, no `.env` do servidor.
4. Os e-mails saem como `Racha <avisos@SEU_DOMINIO>`, e as respostas vão para `contato@SEU_DOMINIO`. Para recebê-las, encaminhe esse endereço para a sua caixa de e-mail (na Cloudflare, *Email Routing*, que é grátis).

Quando os 100 e-mails do dia acabam, pedir o link responde "Não deu para mandar o link agora. Tente de novo depois das 21h ou entre com o Google." A cota volta à meia-noite UTC, 21h em Brasília. Uma chave recusada, a cota do mês esgotada ou um domínio fora do ar aparecem como erro no log da API (`docker compose logs api`), sem o endereço de ninguém.

## Registros de acesso e visitas

O Caddy grava cada pedido em dois arquivos, que viram outro à meia-noite (UTC) e saem sozinhos no prazo. Os prazos estão no [`Caddyfile`](../frontend/Caddyfile) e na página de privacidade, e precisam mudar juntos.

- **Completo** (volume `logs-completo`): com o IP inteiro, por no máximo 7 dias. Serve para bloquear um ataque ou responder a um pedido da Justiça. Só o Caddy enxerga este volume.
- **Mascarado** (volume `logs-mascarado`): sem o final do IP (`177.10.20.0`), por no máximo 30 dias. A API lê esta pasta de hora em hora e guarda só os totais de cada dia, sem IP, na tabela `daily_visits`.

Nos dois, os códigos secretos dos convites e dos links de consulta aparecem como `codigo`, e o cabeçalho Referer não é gravado. A saída do container (`docker compose logs web`) não recebe os pedidos.

Para ler um registro (aqui, os pedidos de hoje com erro 5xx; o `jq` roda no servidor, `sudo apt install jq`):

```bash
docker compose exec web sh -c 'cat /logs/completo/acesso.log' | jq -c 'select(.status >= 500) | {ts, ip: .request.client_ip, uri: .request.uri}'
```

Para ver as visitas por dia (em UTC):

```bash
docker compose exec db psql -U racha -d racha -c "select day, page, views, visitors from daily_visits order by day desc, page limit 40"
```

`views` conta as páginas pedidas ao servidor, e `visitors` conta os visitantes diferentes, por aproximação (o IP sem o final mais o navegador). Quem já tem o app guardado no aparelho abre as páginas pelo cache, sem pedir nada ao servidor. Por isso, os números ficam mais perto de "aparelhos novos por dia" do que de todas as visitas.

## Voltar para uma versão anterior

Cada imagem é marcada com o hash do commit. No servidor:

```bash
cd ~/racha
IMAGE_TAG=<hash-do-commit-anterior> docker compose up -d
```
