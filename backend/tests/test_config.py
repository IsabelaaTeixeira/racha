import pytest
from fastapi.testclient import TestClient
from pydantic import ValidationError

from app.core.config import Settings
from app.main import create_app


def test_docs_disponiveis_em_desenvolvimento() -> None:
    client = TestClient(create_app(Settings(environment="development")))

    assert client.get("/api/docs").status_code == 200
    assert client.get("/api/openapi.json").status_code == 200


def test_docs_desligadas_em_producao() -> None:
    client = TestClient(create_app(Settings(environment="production")))

    assert client.get("/api/docs").status_code == 404
    assert client.get("/api/openapi.json").status_code == 404


def test_ambiente_desconhecido_impede_a_api_de_subir(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("ENVIRONMENT", "prod")

    with pytest.raises(ValidationError):
        Settings()
