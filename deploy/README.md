# Deploy

O deploy é automático: a cada merge na `main` com o CI verde, o GitHub Actions publica as imagens no GHCR e pede ao servidor, por SSH, para subir aquele commit. Esta página descreve a preparação do servidor, feita uma vez só.

Faça as seções 6 e 7 (e-mail e cópia de segurança) antes da 3: o `racha-config` pede as chaves delas.

## 1. A máquina

O exemplo é o Azure for Students, mas o script serve para qualquer VPS com Ubuntu 24.04 LTS (1 vCPU e 1 GB de RAM bastam para começar).

1. Em *Virtual machines → Create*, escolha a região *Chile Central*, a imagem *Ubuntu Server 24.04 LTS* (x64) e o tamanho *B2ats v2*. Em *Disks*, escolha *Premium SSD* de *64 GiB (P6)*. Essa máquina (750 horas por mês) e esse disco são grátis por 12 meses; outro tamanho sai do crédito. O IP estático também sai do crédito.

   As contas de estudante só criam máquinas em algumas regiões, que variam de conta para conta. A lista está em *Policy → Assignments → Allowed resource deployment regions*. Se a máquina ficar em outro país, mude também a página de privacidade, que diz onde os dados ficam.

2. Em *Administrator account*, use *SSH public key*, com uma chave sua. O usuário é seu, para administrar; o do deploy é outro.
3. Em *Networking*, libere as portas de entrada 22, 80 e 443 (TCP), e a 443 (UDP) depois, no grupo de segurança da rede. O IP precisa ser estático.
4. Em *Advanced → Custom data*, cole o arquivo [`server/setup.sh`](server/setup.sh) inteiro. Ele não tem segredo.

O script roda sozinho na primeira vez que a máquina liga e leva uns 5 minutos. Ele instala o Docker, liga o firewall, cria 2 GB de memória extra no disco, deixa o SSH só com chave e sem root, liga as atualizações automáticas (com reinício às 4h30 de Brasília, se precisar) e cria o usuário `deploy`. Para acompanhar:

```bash
sudo tail -f /var/log/cloud-init-output.log   # termina com "servidor pronto"
```

Se esse arquivo não existir ou não falar de "servidor pronto", o campo *Custom data* foi vazio. Rode o script da sua máquina, na pasta do repositório (ele pode rodar mais de uma vez):

```bash
ssh SEU_USUARIO@IP "cat > setup.sh && sudo bash setup.sh 2>&1 | tee setup.log" < deploy/server/setup.sh
```

Portas publicadas pelo Docker (`ports:` no compose) passam por fora do ufw. Por isso só o Caddy publica portas; o banco e a API ficam apenas na rede interna do Docker.

## 2. O domínio e a chave do GitHub Actions

1. No seu provedor de DNS, crie um registro `A` apontando o domínio para o IP da máquina. Na Cloudflare, deixe a nuvem cinza (*DNS only*): o Caddy precisa receber as visitas direto para emitir o certificado, e a API, para limitar as tentativas por IP.
2. Na sua máquina:

   ```bash
   ssh-keygen -t ed25519 -f racha-deploy -N "" -C "github-actions-deploy"
   ssh-keyscan -t ed25519 SEU_DOMINIO > known_hosts_vps
   ```

3. No GitHub, em *Settings → Environments*, crie o ambiente `production` e deixe só o ramo `main` publicar nele (*Deployment branches → Selected branches*). Assim, nenhum outro ramo lê a chave do servidor. Dentro do ambiente, crie os **secrets** `VPS_HOST`, `VPS_USER` (`deploy`), `VPS_SSH_KEY` (conteúdo de `racha-deploy`, a chave privada) e `VPS_KNOWN_HOSTS` (conteúdo de `known_hosts_vps`).

Essa chave só consegue pedir "publique o commit tal". Ela não abre um terminal nem envia arquivos: o `docker-compose.yml` vem de dentro da imagem `racha-backup` do commit pedido.

## 3. A configuração

No servidor, com o seu usuário:

```bash
sudo racha-config
```

Ele sorteia as chaves do app, pergunta o resto (o domínio, as chaves do Resend, do Google e do Backblaze, o endereço do Healthchecks e o conteúdo de `racha-deploy.pub`) e grava tudo em `/opt/racha/.env`, que só o root lê. Pode rodar de novo para trocar um valor; Enter mantém o atual. Depois de trocar, aplique com `sudo sh -c "cd /opt/racha && docker compose up -d"`.

Guarde uma cópia do `/opt/racha/.env` no gerenciador de senhas: num servidor novo, sem a mesma `PIX_KEY`, as chaves Pix guardadas não abrem. Depois apague `racha-deploy`, `racha-deploy.pub` e `known_hosts_vps` da sua máquina.

## 4. Acesso às imagens

As imagens do GHCR nascem privadas. Escolha uma das opções:

- Torne os pacotes `racha-api`, `racha-web` e `racha-backup` públicos (*GitHub → Packages → Package settings*). Para um projeto de código aberto, é o mais simples.
- Ou, no servidor: `sudo docker login ghcr.io` com um token que tenha só a permissão `read:packages`.

## 5. O primeiro deploy

No GitHub, crie a **variável** (não secret) `DEPLOY_ENABLED` com o valor `true`. A partir daí, cada merge na `main` vai para o ar. Para publicar sem esperar um merge, rode de novo o último CI da `main`, ou, no servidor: `sudo racha-deploy "deploy <hash completo do commit>"`.

O deploy só termina bem quando o site responde em `https://SEU_DOMINIO/api/health`. Se ele não responder em 2 minutos, o job falha e o GitHub avisa por e-mail.

### Aviso de site fora do ar

No [UptimeRobot](https://uptimerobot.com) (grátis), crie um monitor do tipo **Keyword** para `https://SEU_DOMINIO/api/health`, com a palavra `"status":"ok"` e o aviso quando ela **não** existir, a cada 5 minutos. O monitor comum (HTTP) pede só o cabeçalho (`HEAD`), que este endereço recusa, e acusaria queda à toa.

## 6. E-mail (Resend)

O link de login e os avisos (como "Sua chave Pix mudou") saem pelo [Resend](https://resend.com), no plano grátis: 3.000 e-mails por mês, no máximo 100 por dia. Sem a chave, a API não sobe em produção.

1. No Resend, adicione o domínio em *Domains* e crie no seu provedor de DNS os registros que ele mostrar: o DKIM (`TXT` em `resend._domainkey`) e dois `CNAME`, em `send` e `rsend`, que cuidam do SPF e das devoluções. Na Cloudflare, o botão *Auto configure* cria os três. Deixe desligados o rastreamento de cliques e aberturas e o *Enable receiving*. Espere o domínio aparecer como verificado.
2. Crie também o registro DMARC, um `TXT` em `_dmarc`, com `v=DMARC1; p=quarantine`. Como só o Resend manda e-mail pelo domínio, assinado com o DKIM dele, um e-mail que se passe pelo Racha vai para o spam.
3. Em *API Keys*, crie uma chave com a permissão *Sending access*, restrita ao domínio. Ela só aparece uma vez: guarde-a no gerenciador de senhas até o `racha-config` pedir (`RESEND_KEY`).
4. Os e-mails saem como `Racha <avisos@SEU_DOMINIO>`, e as respostas vão para `contato@SEU_DOMINIO`. Para recebê-las, encaminhe esse endereço para a sua caixa de e-mail (na Cloudflare, *Email Routing*, que é grátis).

Quando os 100 e-mails do dia acabam, pedir o link responde "Não deu para mandar o link agora. Tente de novo depois das 21h ou entre com o Google." A cota volta à meia-noite UTC, 21h em Brasília. Uma chave recusada, a cota do mês esgotada ou um domínio fora do ar aparecem como erro no log da API (`docker compose logs api`), sem o endereço de ninguém.

## 7. Cópia de segurança (Backblaze, age e Healthchecks)

Todo dia, às 3h de Brasília, o container `backup` exporta o banco, restaura a cópia num banco temporário e compara os totais de cada tabela, criptografa com o [age](https://age-encryption.org) e manda para o [Backblaze B2](https://www.backblaze.com/cloud-storage) (10 GB grátis). Se alguma etapa falhar, nada é enviado, o Healthchecks avisa por e-mail e uma nova tentativa sai em uma hora. As sessões e os links de login ficam fora da cópia: depois de restaurar, todo mundo entra de novo.

Prepare tudo antes de subir o site pela primeira vez:

1. **Par de chaves do age**, na sua máquina, nunca no servidor (`sudo apt install age`):

   ```bash
   age-keygen
   ```

   Guarde a linha `AGE-SECRET-KEY-...` no gerenciador de senhas: sem ela, nenhuma cópia abre. A chave pública (`age1...`) vai em `BACKUP_AGE_RECIPIENT`, no `.env` do servidor.

2. **Bucket no Backblaze**: crie um bucket privado, com um nome difícil de adivinhar. A região aparece no endereço dele (`s3.us-east-005.backblazeb2.com`). Nas regras de ciclo de vida, escolha uma regra própria para o bucket inteiro (prefixo vazio): esconder **27** dias depois do envio e apagar **1** dia depois de esconder. A regra roda uma vez por dia, então cada arquivo some entre 28 e 30 dias depois. O prazo de 30 dias está na página de privacidade, e os dois precisam mudar juntos. Não ligue o Object Lock, que impede a regra de apagar.

3. **Duas chaves do Backblaze**, criadas pela [linha de comando](https://www.backblaze.com/docs/cloud-storage-command-line-tools), que deixa escolher cada permissão:

   ```bash
   b2 key create --bucket NOME_DO_BUCKET racha-servidor writeFiles
   b2 key create --bucket NOME_DO_BUCKET racha-restaurar listFiles,readFiles
   ```

   A primeira só grava e vai no `.env` (`BACKUP_KEY_ID` e `BACKUP_KEY`): quem invadir o servidor não lê, não lista e não apaga as cópias. A segunda fica só no gerenciador de senhas.

4. **Healthchecks.io**: crie um *check* com período de 1 dia e tolerância de 3 horas, e ponha o endereço dele em `HEALTHCHECK_URL`. O sinal não leva nenhum dado do app.

Na primeira vez que o container sobe, a cópia sai na hora. Confira com `docker compose logs backup`. Para fazer uma cópia agora: `docker compose run --rm backup backup`.

### O ensaio, a cada 3 meses

Na sua máquina, com a chave de leitura e a chave privada à mão:

```bash
make restore-check
```

Ele abre a cópia mais nova num banco descartável, na memória, mostra quantas contas e rachas voltaram e apaga tudo. É a única prova de que a chave privada guardada abre mesmo as cópias.

### Restaurar de verdade

No servidor (num novo, faça antes as seções 1 a 5, com o mesmo `.env` guardado no gerenciador de senhas):

```bash
sudo -i
cd /opt/racha
docker compose stop web api backup
docker compose up -d --wait db
docker compose run --rm --no-deps backup restore   # a mais nova; "restore --list" mostra todas
docker compose run --rm migrate                    # refaz as exclusões de conta
docker compose up -d
```

O `restore` pede a chave de leitura e a chave privada no terminal e não grava nenhuma. Ele não apaga nada: o banco de antes fica com o nome `racha_antes_<data>`.

A lista das contas excluídas é guardada no Backblaze na hora de cada exclusão, só com o identificador aleatório. O `restore` junta essa lista à cópia, e o `migrate` exclui de novo quem tinha saído. Por isso, **não suba a API sem o `migrate` terminar bem**.

Depois de conferir o site, apague o banco antigo, no máximo em 30 dias, porque ele pode ter dados de contas excluídas:

```bash
docker compose exec db psql -U racha -d racha -c "\l"
docker compose exec db dropdb -U racha racha_antes_<data>
```

## Registros de acesso e visitas

O Caddy grava cada pedido em dois arquivos, que viram outro à meia-noite (UTC) e saem sozinhos no prazo. Os prazos estão no [`Caddyfile`](../frontend/Caddyfile) e na página de privacidade, e precisam mudar juntos.

- **Completo** (volume `logs-completo`): com o IP inteiro, por no máximo 7 dias. Serve para bloquear um ataque ou responder a um pedido da Justiça. Só o Caddy enxerga este volume.
- **Mascarado** (volume `logs-mascarado`): sem o final do IP (`177.10.20.0`), por no máximo 30 dias. A API lê esta pasta de hora em hora e guarda só os totais de cada dia, sem IP, na tabela `daily_visits`.

Nos dois, os códigos secretos dos convites e dos links de consulta aparecem como `codigo`, e não são gravados o que vem depois do `?`, o cabeçalho Referer nem o Location. A saída do container (`docker compose logs web`) não recebe nenhum pedido, nem os que falham: a falha vai para o completo, com o motivo em `msg` e o nome `http.log.error.racha`, além da linha comum do pedido.

Quem confere é o [`check-logs.sh`](../frontend/scripts/check-logs.sh), no CI. Para testar uma mudança no `Caddyfile`: `frontend/scripts/check-logs.sh ghcr.io/isabelaateixeira/racha-web:latest frontend/Caddyfile`.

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
sudo racha-deploy "deploy <hash completo do commit anterior>"
```

A versão no ar é a `IMAGE_TAG` do `/opt/racha/.env`. O próximo merge na `main` publica a versão mais nova de novo.

Os comandos `docker compose` desta página rodam como root, em `/opt/racha` (`sudo -i` e `cd /opt/racha`).
