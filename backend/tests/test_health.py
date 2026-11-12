from typing import NoReturn

from fastapi.testclient import TestClient
from sqlalchemy.exc import OperationalError

from app.core.db import get_session
from app.main import app


def test_health_com_banco_no_ar(client: TestClient) -> None:
    # Teste de integração: usa o Postgres de verdade apontado por DATABASE_URL
    response = client.get("/api/health")

    assert response.status_code == 200
    assert response.json() == {"status": "ok", "database": "ok"}


class SessaoQuebrada:
    """Imita uma sessão do SQLAlchemy cujo banco está fora do ar."""

    def execute(self, *args: object, **kwargs: object) -> NoReturn:
        raise OperationalError("SELECT 1", {}, Exception("connection refused"))


def test_health_com_banco_fora_do_ar(client: TestClient) -> None:
    app.dependency_overrides[get_session] = SessaoQuebrada

    response = client.get("/api/health")

    assert response.status_code == 503
    assert response.json() == {"status": "error", "database": "unreachable"}
