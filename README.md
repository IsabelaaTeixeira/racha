# Racha

Aplicativo web para dividir despesas entre amigos. Cada pessoa lança o que pagou, o app calcula quem deve quanto a quem e gera o QR code Pix para acertar as contas.

> No ar em [racha.dev](https://racha.dev), e ainda em desenvolvimento. O M1 (identidade visual, contas com link no e-mail e Google, e o app instalável), o M2 (rachas, convite por link, admins e saída), o M3 (contas com as seis formas de dividir, taxa de serviço e saldo de cada pessoa) o M4 (quem deve a quem, com simplificação das dívidas, pagamentos parciais e encerramento do racha) a comanda aberta (anotar os pedidos durante a noite e fechar a conta no fim) e o M5 (Pix com QR code e copia e cola, chaves criptografadas e o link de consulta para quem não tem conta) estão prontos. O envio de e-mail, a privacidade da conta (excluir a conta e baixar os próprios dados), a página inicial com a privacidade e os termos, e o backup criptografado também estão prontos. A próxima parte é o **M6, lembretes**.

## Stack

- **Backend:** C# com .NET 10 (ASP.NET Core, Minimal APIs), Entity Framework Core, PostgreSQL
- **Frontend:** React 19, TypeScript, Vite, Tailwind CSS
- **Infra:** Docker Compose, Caddy (HTTPS automático), GitHub Actions, GitHub Container Registry, VPS

## Arquitetura

```
Navegador ──HTTPS──> Caddy ──┬── /      → arquivos estáticos do React
                             └── /api/* → API (ASP.NET Core) ──> PostgreSQL
```

O frontend e a API ficam no mesmo domínio, então não há CORS para configurar.

## Como rodar

Pré-requisitos: Docker, [SDK do .NET 10](https://learn.microsoft.com/dotnet/core/install/linux) e Node 26. Para os hooks de commit, [uv](https://docs.astral.sh/uv/) (`uvx pre-commit install`).

```bash
make db       # sobe o Postgres de desenvolvimento (porta 5433)
make api      # API em http://localhost:8000 (documentação em /api/openapi/v1.json)
make web      # frontend em http://localhost:5173
make check    # roda as mesmas verificações do CI
make stack    # tudo em containers, como em produção: http://localhost:8080
make backup-test  # testa a cópia de segurança e a restauração, de ponta a ponta
```

Rode `make` sem argumentos para ver todos os comandos.

### Entrar no app em desenvolvimento

- **Link e código no e-mail:** em produção, os e-mails saem pelo [Resend](https://resend.com) (configuração em [deploy/README.md](deploy/README.md)). Em desenvolvimento, sem a chave do Resend, o link de login e o código de 6 dígitos aparecem no terminal da API (`make api`), e nem o link nem o código vão para o log fora dele. O `make stack` não manda e-mail para fora: lá, pedir o link responde que o envio está indisponível.
- **Google (opcional):** crie no Google Cloud um cliente OAuth do tipo "Aplicativo da Web", com a origem `http://localhost:5173` e o URI de redirecionamento `http://localhost:5173/api/auth/google/callback`. Guarde as chaves nos segredos do usuário do .NET, fora do repositório (comece a linha com um espaço para o segredo não ficar no histórico do terminal):

  ```bash
  cd backend/src/Racha.Api
   dotnet user-secrets set Authentication:Google:ClientId "<id do cliente>"
   dotnet user-secrets set Authentication:Google:ClientSecret "<segredo do cliente>"
  ```

  Sem as chaves, a tela de entrar mostra só o link no e-mail.

## Documentação

- [`docs/visao.md`](docs/visao.md): o que o Racha é, para quem e o que fica de fora
- [`docs/adr/`](docs/adr/README.md): registro das decisões de arquitetura
- [`docs/seguranca.md`](docs/seguranca.md): o que o app protege, como, e o que ainda pode dar errado
- [`deploy/README.md`](deploy/README.md): como preparar o servidor
- [`SECURITY.md`](SECURITY.md): como relatar uma vulnerabilidade

## Licença

[MIT](LICENSE): você pode usar, copiar e modificar o código, desde que mantenha o aviso de autoria.
