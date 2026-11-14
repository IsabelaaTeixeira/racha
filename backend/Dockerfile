# Etapa 1: instala as dependências num ambiente virtual
FROM python:3.15-slim AS builder

COPY --from=ghcr.io/astral-sh/uv:0.13.7 /uv /bin/uv

# Bytecode pré-compilado acelera a inicialização. Copiar os arquivos, em vez de
# criar links para o cache, permite levar o .venv para a etapa final.
ENV UV_COMPILE_BYTECODE=1 \
    UV_LINK_MODE=copy \
    UV_PYTHON_DOWNLOADS=0

WORKDIR /app

# Dependências antes do código: o Docker reaproveita esta camada enquanto o uv.lock não mudar
COPY pyproject.toml uv.lock ./
RUN --mount=type=cache,target=/root/.cache/uv \
    uv sync --locked --no-dev --no-install-project

COPY app ./app

# Etapa 2: imagem final, sem o uv e sem nada usado só no build
FROM python:3.15-slim

# - apt-get upgrade aplica as correções de segurança do Debian publicadas depois da imagem base.
# - O pip sai porque nada é instalado em produção, e ele traz cópias próprias de bibliotecas
#   (urllib3, msgpack) que acumulam vulnerabilidades. A aplicação usa só o .venv.
RUN apt-get update \
    && apt-get upgrade -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/* \
    && python -m pip uninstall --yes pip \
    && useradd --system --uid 10001 --no-create-home racha

WORKDIR /app
COPY --from=builder /app /app

ENV PATH="/app/.venv/bin:$PATH" \
    PYTHONUNBUFFERED=1

USER racha
EXPOSE 8000

# Confiar nos cabeçalhos X-Forwarded-* de qualquer origem é seguro aqui porque a porta
# da API não é publicada: só o Caddy a alcança, pela rede interna do Docker.
CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8000", "--proxy-headers", "--forwarded-allow-ips", "*"]
