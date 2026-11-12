from fastapi import FastAPI

from app.api import health
from app.core.config import Settings, get_settings


def create_app(settings: Settings) -> FastAPI:
    # A documentação interativa só existe em desenvolvimento. Em produção ninguém
    # precisa dela, e ela mostraria a qualquer pessoa o mapa completo da API.
    docs_enabled = settings.environment == "development"

    app = FastAPI(
        title="Racha API",
        version="0.1.0",
        # Tudo fica sob /api, o mesmo prefixo que o Caddy usa para encaminhar para cá
        docs_url="/api/docs" if docs_enabled else None,
        redoc_url=None,
        openapi_url="/api/openapi.json" if docs_enabled else None,
    )
    app.include_router(health.router, prefix="/api")
    return app


app = create_app(get_settings())
