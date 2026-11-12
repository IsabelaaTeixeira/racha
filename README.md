# Racha

Aplicativo web para dividir despesas entre amigos. Cada pessoa lança o que pagou, o app calcula quem deve quanto a quem e gera o QR code Pix para acertar as contas.

> Em desenvolvimento. Marco atual: **M0, esqueleto no ar**: API com `/api/health`, página inicial, CI/CD e deploy preparados.

## Stack

- **Backend:** Python 3.13, FastAPI, SQLAlchemy, PostgreSQL
- **Frontend:** React 19, TypeScript, Vite, Tailwind CSS
- **Infra:** Docker Compose, Caddy (HTTPS automático), GitHub Actions, GitHub Container Registry, VPS

## Arquitetura

```
Navegador ──HTTPS──> Caddy ──┬── /      → arquivos estáticos do React
                             └── /api/* → API (FastAPI) ──> PostgreSQL
```

O frontend e a API ficam no mesmo domínio, então não há CORS para configurar.

## Como rodar

Pré-requisitos: Docker, [uv](https://docs.astral.sh/uv/) e Node 24.

```bash
make db       # sobe o Postgres de desenvolvimento (porta 5433)
make api      # API em http://localhost:8000/api/docs
make web      # frontend em http://localhost:5173
make check    # roda as mesmas verificações do CI
make stack    # tudo em containers, como em produção: http://localhost:8080
```

Rode `make` sem argumentos para ver todos os comandos.

## Documentação

- [`docs/adr/`](docs/adr/): registro das decisões de arquitetura
- [`deploy/README.md`](deploy/README.md): como preparar o servidor
- [`SECURITY.md`](SECURITY.md): como relatar uma vulnerabilidade
