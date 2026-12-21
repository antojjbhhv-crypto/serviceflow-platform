import importlib

import pytest
from fastapi.testclient import TestClient

pytest.importorskip("psycopg")


def test_health_is_public(monkeypatch):
    monkeypatch.delenv("ANALYTICS_API_KEY", raising=False)
    import app as analytics_app

    importlib.reload(analytics_app)
    client = TestClient(analytics_app.app)

    assert client.get("/health").status_code == 200


def test_analytics_rejects_missing_or_wrong_key(monkeypatch):
    monkeypatch.setenv("ANALYTICS_API_KEY", "test-key")
    import app as analytics_app

    importlib.reload(analytics_app)
    client = TestClient(analytics_app.app)

    assert client.get("/analytics/v1/dashboard").status_code == 401
    assert client.get(
        "/analytics/v1/dashboard",
        headers={"X-Analytics-Key": "wrong"},
    ).status_code == 401


def test_analytics_fails_closed_when_key_is_not_configured(monkeypatch):
    monkeypatch.delenv("ANALYTICS_API_KEY", raising=False)
    import app as analytics_app

    importlib.reload(analytics_app)
    client = TestClient(analytics_app.app)

    assert client.get("/health").status_code == 200
    response = client.get("/analytics/v1/dashboard")
    assert response.status_code == 503
    assert "not configured" in response.json()["detail"]
