from collections.abc import Iterator

from sqlalchemy import create_engine
from sqlalchemy.orm import Session, sessionmaker

from app.core.config import get_settings

engine = create_engine(
    get_settings().database_url,
    # Testa a conexão antes de usá-la, para não falhar com conexões que o banco já fechou
    pool_pre_ping=True,
    # Sem isso, um banco inacessível pode travar a requisição por muito tempo
    connect_args={"connect_timeout": 5},
)
SessionLocal = sessionmaker(bind=engine, autoflush=False, expire_on_commit=False)


def get_session() -> Iterator[Session]:
    """Dependência do FastAPI: uma sessão por requisição, sempre fechada no fim."""
    with SessionLocal() as session:
        yield session
