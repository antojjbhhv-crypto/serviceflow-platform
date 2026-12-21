from fastapi.testclient import TestClient

from app import STOCK, app

client = TestClient(app)


def test_reservation_is_idempotent():
    request = {
        "requestId": "test-1",
        "warehouseId": "warehouse-01",
        "items": [{"sku": "SSD-001", "quantity": 1}],
    }

    first = client.post("/api/v1/reservations", json=request)
    second = client.post("/api/v1/reservations", json=request)

    assert first.status_code == 200
    assert first.json()["status"] == "reserved"
    assert first.json()["reservationId"] == second.json()["reservationId"]


def test_insufficient_stock_fails():
    response = client.post(
        "/api/v1/reservations",
        json={
            "requestId": "test-2",
            "items": [{"sku": "NO-SUCH-SKU", "quantity": 99}],
        },
    )

    assert response.status_code == 200
    assert response.json()["status"] == "failed"
    assert "Insufficient stock" in response.json()["error"]


def test_release_returns_stock():
    before = STOCK["RAM-016"]
    response = client.post(
        "/api/v1/reservations",
        json={
            "requestId": "test-3",
            "items": [{"sku": "RAM-016", "quantity": 2}],
        },
    )
    reservation_id = response.json()["reservationId"]

    release = client.post(f"/api/v1/reservations/{reservation_id}/release")

    assert release.json()["status"] == "released"
    assert STOCK["RAM-016"] == before
