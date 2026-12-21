from fastapi.testclient import TestClient

from app import STOCK, app

client = TestClient(app)


def test_reserve_idempotent_and_release():
    STOCK["SSD-001"] = 5
    payload = {"requestId": "sf-wo-1-1", "payloadHash": "sha256:abc", "items": [{"sku": "SSD-001", "quantity": 2}]}
    first = client.post("/api/v1/reservations", json=payload)
    assert first.status_code == 200
    assert first.json()["status"] == "reserved"
    reservation_id = first.json()["reservationId"]
    again = client.post("/api/v1/reservations", json=payload)
    assert again.json()["reservationId"] == reservation_id
    assert STOCK["SSD-001"] == 3
    fetched = client.get(f"/api/v1/reservations/{reservation_id}")
    assert fetched.json()["status"] == "reserved"
    released = client.post(f"/api/v1/reservations/{reservation_id}/release", json={"reason": "work_order_cancelled"})
    assert released.json()["status"] == "released"
    assert STOCK["SSD-001"] == 5
    second_release = client.post(f"/api/v1/reservations/{reservation_id}/release")
    assert second_release.json()["status"] == "released"


def test_conflict_and_catalog_and_stocks():
    payload = {"requestId": "sf-wo-2-1", "payloadHash": "sha256:one", "items": [{"sku": "SSD-001", "quantity": 1}]}
    assert client.post("/api/v1/reservations", json=payload).status_code == 200
    conflict = dict(payload, payloadHash="sha256:two")
    assert client.post("/api/v1/reservations", json=conflict).status_code == 409
    assert client.get("/api/v1/nomenclature").json()["total"] >= 3
    stocks = client.get("/api/v1/stocks").json()
    assert stocks["warehouseId"] == "warehouse-01"
    assert stocks["items"]


def test_partial_reservation_is_reported_and_released():
    STOCK["FAN-120"] = 1
    payload = {
        "requestId": "sf-wo-partial-1",
        "payloadHash": "sha256:partial",
        "items": [{"sku": "FAN-120", "quantity": 3}],
    }
    response = client.post("/api/v1/reservations", json=payload)
    assert response.status_code == 200
    body = response.json()
    assert body["status"] == "partial"
    assert body["items"][0]["requested"] == 3
    assert body["items"][0]["reserved"] == 1
    reservation_id = body["reservationId"]
    fetched = client.get(f"/api/v1/reservations/{reservation_id}")
    assert fetched.json()["status"] == "partial"
    released = client.post(f"/api/v1/reservations/{reservation_id}/release", json={"reason": "partial_compensation"})
    assert released.json()["status"] == "released"
    assert STOCK["FAN-120"] == 1


def test_serviceflow_token_header_is_enforced(monkeypatch):
    monkeypatch.setenv("SERVICEFLOW_TOKEN", "test-secret-token")
    STOCK["SSD-001"] = 5
    payload = {"requestId": "sf-token-1", "items": [{"sku": "SSD-001", "quantity": 1}]}
    assert client.post("/api/v1/reservations", json=payload).status_code == 401
    ok = client.post(
        "/api/v1/reservations",
        json=payload,
        headers={"X-ServiceFlow-Token": "test-secret-token"},
    )
    assert ok.status_code == 200
