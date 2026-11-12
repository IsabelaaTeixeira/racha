from fastapi import FastAPI

from app.api import health

app = FastAPI(
    title="Racha API",
    version="0.1.0",
    # Tudo fica sob /api, o mesmo prefixo que o Caddy usa para encaminhar para cá
    docs_url="/api/docs",
    redoc_url=None,
    openapi_url="/api/openapi.json",
)

app.include_router(health.router, prefix="/api")
