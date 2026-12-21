from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timedelta
from statistics import mean


@dataclass(frozen=True)
class RepairRecord:
    work_order_id: str
    request_id: str
    technician_name: str
    created_at: datetime
    completed_at: datetime | None
    labor_cost: float
    parts_cost: float
    status: str


def mttr_hours(records: list[RepairRecord]) -> float | None:
    durations = [
        (record.completed_at - record.created_at).total_seconds() / 3600
        for record in records
        if record.completed_at is not None and record.completed_at >= record.created_at
    ]
    return round(mean(durations), 2) if durations else None


def sla_compliance(records: list[RepairRecord], target_hours: float = 72.0) -> float | None:
    finished = [record for record in records if record.completed_at is not None]
    if not finished:
        return None

    within_sla = [
        record
        for record in finished
        if record.completed_at - record.created_at <= timedelta(hours=target_hours)
    ]
    return round(len(within_sla) / len(finished) * 100, 1)


def average_repair_cost(records: list[RepairRecord]) -> float | None:
    if not records:
        return None
    return round(mean(record.labor_cost + record.parts_cost for record in records), 2)


def technician_workload(records: list[RepairRecord]) -> list[dict[str, object]]:
    grouped: dict[str, list[RepairRecord]] = {}
    for record in records:
        name = record.technician_name or "Unassigned"
        grouped.setdefault(name, []).append(record)

    return [
        {
            "technician": name,
            "workOrders": len(items),
            "completed": sum(1 for item in items if item.completed_at is not None),
            "mttrHours": mttr_hours(items),
        }
        for name, items in sorted(grouped.items())
    ]


def status_breakdown(records: list[RepairRecord]) -> dict[str, int]:
    result: dict[str, int] = {}
    for record in records:
        result[record.status] = result.get(record.status, 0) + 1
    return dict(sorted(result.items()))
