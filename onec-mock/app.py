from __future__ import annotations

import os
from datetime import datetime, timezone
from threading import Lock

from fastapi import Depends, FastAPI, Header, HTTPException
from pydantic import BaseModel, Field

app = FastAPI(title="ServiceFlow 1C mock", version="1.0.0")


def require_token(x_serviceflow_token: str | None = Header(default=None)) -> None:
    expected = os.environ.get("SERVICEFLOW_TOKEN")
    if expected and x_serviceflow_token != expected:
        raise HTTPException(
            status_code=401,
            detail={"code": "unauthorized", "message": "Invalid X-ServiceFlow-Token", "retryable": False},
        )

STOCK = {"SSD-001": 5, "RAM-016": 10, "FAN-120": 3}
LOCK = Lock()
REQUESTS: dict[str, dict] = {}
RESERVATIONS: dict[str, dict] = {}
REQUEST_HASHES: dict[str, str] = {}


class Item(BaseModel):
    sku: str
    quantity: int = Field(gt=0)


class ReservationRequest(BaseModel):
    requestId: str
    payloadHash: str | None = None
    workOrderId: str | None = None
    warehouseId: str = "warehouse-01"
    items: list[Item]


class ReleaseRequest(BaseModel):
    requestId: str | None = None
    reason: str | None = None


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.get("/api/v1/nomenclature", dependencies=[Depends(require_token)])
def nomenclature(page: int = 1, pageSize: int = 50) -> dict:
    items = [
        {
            "externalId": f"1c-nom-{sku.lower()}",
            "sku": sku,
            "name": f"Part {sku}",
            "unit": "pcs",
            "unitPrice": 10.0,
            "currency": "EUR",
            "isActive": True,
            "modifiedAt": datetime.now(timezone.utc).isoformat(),
        }
        for sku in sorted(STOCK)
    ]
    start = max(0, (page - 1) * pageSize)
    return {"items": items[start:start + pageSize], "nextPage": None, "total": len(items)}


@app.get("/api/v1/stocks", dependencies=[Depends(require_token)])
def stocks(warehouseId: str = "warehouse-01") -> dict:
    return {
        "capturedAt": datetime.now(timezone.utc).isoformat(),
        "warehouseId": warehouseId,
        "items": [
            {"sku": sku, "available": f"{count:.4f}"}
            for sku, count in sorted(STOCK.items())
        ],
    }


@app.get("/api/v1/reservations/{reservation_id}", dependencies=[Depends(require_token)])
def get_reservation(reservation_id: str) -> dict:
    with LOCK:
        reservation = RESERVATIONS.get(reservation_id)
        if reservation is None:
            # Reconciliation may pass the stable requestId when a timed-out
            # response has not yet revealed a reservationId.
            for candidate_id, candidate in RESERVATIONS.items():
                if candidate["requestId"] == reservation_id:
                    reservation_id = candidate_id
                    reservation = candidate
                    break
        if reservation is None:
            return {
                "reservationId": reservation_id,
                "requestId": None,
                "status": "not_found",
                "items": [],
            }
        return {
            "reservationId": reservation_id,
            "requestId": reservation["requestId"],
            "status": reservation["status"],
            "items": reservation["items"],
        }


@app.post("/api/v1/reservations", dependencies=[Depends(require_token)])
def reserve(request: ReservationRequest) -> dict:
    with LOCK:
        if request.payloadHash is not None:
            previous_hash = REQUEST_HASHES.get(request.requestId)
            if previous_hash is not None and previous_hash != request.payloadHash:
                raise HTTPException(
                    status_code=409,
                    detail={"code": "request_conflict", "message": "requestId already used with another payloadHash", "retryable": False},
                )
            REQUEST_HASHES[request.requestId] = request.payloadHash

        existing = REQUESTS.get(request.requestId)
        if existing is not None:
            return existing

        reserved: list[dict] = []
        all_reserved = True

        for item in request.items:
            available = STOCK.get(item.sku, 0)
            take = min(available, item.quantity)
            if take > 0:
                STOCK[item.sku] = available - take
            if take < item.quantity:
                all_reserved = False
            reserved.append({"sku": item.sku, "requested": item.quantity, "reserved": take})

        total_reserved = sum(item["reserved"] for item in reserved)
        if total_reserved == 0:
            result = {
                "requestId": request.requestId,
                "status": "failed",
                "reservationId": None,
                "items": reserved,
                "error": "Insufficient stock for all requested items.",
            }
            REQUESTS[request.requestId] = result
            return result

        status = "reserved" if all_reserved else "partial"
        reservation_id = f"1c-res-{len(RESERVATIONS) + 1:04d}"
        RESERVATIONS[reservation_id] = {
            "requestId": request.requestId,
            "status": status,
            "items": [{"sku": item["sku"], "reserved": item["reserved"]} for item in reserved if item["reserved"] > 0],
        }
        result = {
            "requestId": request.requestId,
            "status": status,
            "reservationId": reservation_id,
            "items": reserved,
            "error": None,
        }
        REQUESTS[request.requestId] = result
        return result


@app.post("/api/v1/reservations/{reservation_id}/release", dependencies=[Depends(require_token)])
def release(reservation_id: str, _request: ReleaseRequest | None = None) -> dict:
    with LOCK:
        reservation = RESERVATIONS.get(reservation_id)
        if reservation is None:
            return {"reservationId": reservation_id, "status": "not_found"}

        if reservation["status"] in ("reserved", "partial"):
            for item in reservation["items"]:
                STOCK[item["sku"]] = STOCK.get(item["sku"], 0) + item["reserved"]
            reservation["status"] = "released"

        return {"reservationId": reservation_id, "status": reservation["status"]}
