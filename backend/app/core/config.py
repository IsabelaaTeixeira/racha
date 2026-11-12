from functools import lru_cache

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    """Configuração lida de variáveis de ambiente (ou de um arquivo .env)."""

    model_config = SettingsConfigDict(env_file=".env", extra="ignore")

    # O padrão aponta para o Postgres do docker-compose de desenvolvimento.
    # Em produção, DATABASE_URL sempre vem do ambiente.
    database_url: str = "postgresql+psycopg://racha:racha@localhost:5433/racha"
    environment: str = "development"


@lru_cache
def get_settings() -> Settings:
    return Settings()
