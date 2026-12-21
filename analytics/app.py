from __future__ import annotations

import hmac
import logging
import os
from datetime import datetime
from typing import Any

import psycopg
from fastapi import Depends, FastAPI, Header, HTTPException, Query
from fastapi.responses import Response
from fastapi.middleware.cors import CORSMiddleware
from psycopg.rows import dict_row

from metrics import (
    RepairRecord,
    average_repair_cost,
    mttr_hours,
    sla_compliance,
    status_breakdown,
    technician_workload,
)

DATABASE_URL = os.getenv(
    "DATABASE_URL",
    "postgresql://serviceflow:serviceflow@localhost:5432/serviceflow",
)

logger = logging.getLogger("serviceflow.analytics.api")

ANALYTICS_API_KEY = os.getenv("ANALYTICS_API_KEY")
ANALYTICS_ALLOWED_ORIGINS = [
    origin.strip()
    for origin in os.getenv("ANALYTICS_ALLOWED_ORIGINS", "").split(",")
    if origin.strip()
]


def require_analytics_key(x_analytics_key: str | None = Header(default=None)) -> None:
    if not ANALYTICS_API_KEY:
        raise HTTPException(
            status_code=503,
            detail="Analytics API is unavailable: ANALYTICS_API_KEY is not configured.",
        )

    if not x_analytics_key or not hmac.compare_digest(x_analytics_key, ANALYTICS_API_KEY):
        raise HTTPException(status_code=401, detail="Analytics API key is required.")


app = FastAPI(title="ServiceFlow Analytics", version="0.1.0")
# Cross-origin access is disabled unless an explicit allow-list is configured.
app.add_middleware(
    CORSMiddleware,
    allow_origins=ANALYTICS_ALLOWED_ORIGINS,
    allow_methods=["GET"],
    allow_headers=["X-Analytics-Key"],
)


def load_records(start: datetime | None, end: datetime | None) -> list[RepairRecord]:
    filters = []
    parameters: list[Any] = []

    if start is not None:
        filters.append("wo.created_at >= %s")
        parameters.append(start)
    if end is not None:
        filters.append("wo.created_at < %s")
        parameters.append(end)

    where = f"WHERE {' AND '.join(filters)}" if filters else ""

    try:
        with psycopg.connect(DATABASE_URL, row_factory=dict_row) as connection:
            with connection.cursor() as cursor:
                cursor.execute(
                    f"""
                    SELECT wo.id AS work_order_id,
                           wo.service_request_id AS request_id,
                           COALESCE(wo.technician_name, '') AS technician_name,
                           wo.created_at,
                           wo.completed_at,
                           COALESCE(wo.labor_cost, 0)::float8 AS labor_cost,
                           COALESCE(wo.parts_cost, 0)::float8 AS parts_cost,
                           wo.status
                    FROM work_orders wo
                    {where}
                    ORDER BY wo.created_at DESC
                    """,
                    parameters,
                )
                rows = cursor.fetchall()
    except psycopg.Error as error:
        logger.exception("Analytics database query failed")
        raise HTTPException(status_code=503, detail="Analytics database unavailable.") from error

    return [
        RepairRecord(
            work_order_id=str(row["work_order_id"]),
            request_id=str(row["request_id"]),
            technician_name=row["technician_name"],
            created_at=row["created_at"],
            completed_at=row["completed_at"],
            labor_cost=row["labor_cost"],
            parts_cost=row["parts_cost"],
            status=row["status"],
        )
        for row in rows
    ]


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}


@app.get("/analytics/v1/dashboard")
def dashboard(
    start: datetime | None = Query(default=None),
    end: datetime | None = Query(default=None),
    _: None = Depends(require_analytics_key),
) -> dict[str, Any]:
    records = load_records(start, end)
    completed = [record for record in records if record.completed_at is not None]
    return {
        "requests": len(records),
        "completed": len(completed),
        "mttrHours": mttr_hours(records),
        "slaCompliance": sla_compliance(records),
        "averageRepairCost": average_repair_cost(records),
        "totalRepairCost": round(sum(r.labor_cost + r.parts_cost for r in records), 2),
        "statuses": status_breakdown(records),
    }


@app.get("/analytics/v1/repairs")
def repairs(
    start: datetime | None = Query(default=None),
    end: datetime | None = Query(default=None),
    _: None = Depends(require_analytics_key),
) -> dict[str, Any]:
    records = load_records(start, end)
    return {
        "mttrHours": mttr_hours(records),
        "averageRepairCost": average_repair_cost(records),
        "completed": sum(1 for record in records if record.completed_at is not None),
    }


@app.get("/analytics/v1/sla")
def sla(
    start: datetime | None = Query(default=None),
    end: datetime | None = Query(default=None),
    _: None = Depends(require_analytics_key),
) -> dict[str, Any]:
    records = load_records(start, end)
    return {
        "targetHours": 72,
        "compliance": sla_compliance(records),
        "completed": sum(1 for record in records if record.completed_at is not None),
    }


@app.get("/analytics/v1/technicians")
def technicians(
    start: datetime | None = Query(default=None),
    end: datetime | None = Query(default=None),
    _: None = Depends(require_analytics_key),
) -> list[dict[str, Any]]:
    return technician_workload(load_records(start, end))


@app.get("/analytics/v1/parts-consumption")
def parts_consumption(_: None = Depends(require_analytics_key)) -> list[dict[str, Any]]:
    try:
        with psycopg.connect(DATABASE_URL, row_factory=dict_row) as connection:
            with connection.cursor() as cursor:
                cursor.execute(
                    """
                    SELECT p.sku,
                           p.name,
                           SUM(r.quantity)::int AS quantity,
                           SUM(r.quantity * p.unit_price)::float8 AS cost
                    FROM part_reservations r
                    JOIN parts p ON p.id = r.part_id
                    WHERE r.status = 'Reserved'
                    GROUP BY p.sku, p.name
                    ORDER BY quantity DESC
                    """
                )
                return [dict(row) for row in cursor.fetchall()]
    except psycopg.Error as error:
        logger.exception("Analytics database query failed")
        raise HTTPException(status_code=503, detail="Analytics database unavailable.") from error


@app.get("/analytics/v1/consumer")
def consumer_stats(_: None = Depends(require_analytics_key)) -> dict[str, Any]:
    try:
        with psycopg.connect(DATABASE_URL, row_factory=dict_row) as connection:
            with connection.cursor() as cursor:
                cursor.execute("SELECT metric, value FROM analytics_consumer_stats")
                stats = {row["metric"]: int(row["value"]) for row in cursor.fetchall()}
                cursor.execute(
                    """
                    SELECT event_type, event_date, event_count
                    FROM analytics_event_projection
                    ORDER BY event_date DESC, event_type
                    """
                )
                projection = [dict(row) for row in cursor.fetchall()]
    except psycopg.Error as error:
        logger.exception("Analytics database query failed")
        raise HTTPException(status_code=503, detail="Analytics database unavailable.") from error

    return {
        "processed": stats.get("processed", 0),
        "duplicates": stats.get("duplicates", 0),
        "retried": stats.get("retried", 0),
        "deadLettered": stats.get("dead_lettered", 0),
        "projection": projection,
    }

@app.get("/analytics/v1/repairs/export.csv")
def export_csv(
    start: datetime | None = Query(default=None),
    end: datetime | None = Query(default=None),
    _: None = Depends(require_analytics_key),
) -> Response:
    records = load_records(start, end)
    lines = ["work_order_id,technician_name,status,created_at,completed_at,labor_cost,parts_cost"]
    for record in records:
        lines.append(",".join([
            record.work_order_id,
            '"' + record.technician_name.replace('"', '""') + '"',
            record.status,
            record.created_at.isoformat(),
            record.completed_at.isoformat() if record.completed_at else "",
            str(record.labor_cost),
            str(record.parts_cost),
        ]))
    return Response("\n".join(lines) + "\n", media_type="text/csv", headers={"Content-Disposition": "attachment; filename=repairs.csv"})
