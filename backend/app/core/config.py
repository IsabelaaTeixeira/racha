from functools import lru_cache
from typing import Literal

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    """Configuração lida de variáveis de ambiente (ou de um arquivo .env)."""

    model_config = SettingsConfigDict(env_file=".env", extra="ignore")

    # O padrão aponta para o Postgres do docker-compose de desenvolvimento.
    # Em produção, DATABASE_URL sempre vem do ambiente.
    database_url: str = "postgresql+psycopg://racha:racha@localhost:5433/racha"

    # Qualquer outro valor impede a API de subir. Assim um erro de digitação
    # (ex.: "prod") não liga, sem ninguém perceber, o que é só de desenvolvimento.
    environment: Literal["development", "production"] = "development"


@lru_cache
def get_settings() -> Settings:
    return Settings()
