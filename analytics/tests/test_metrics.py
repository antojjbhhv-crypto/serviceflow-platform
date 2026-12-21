from datetime import datetime, timedelta

from metrics import (
    RepairRecord,
    average_repair_cost,
    mttr_hours,
    sla_compliance,
    status_breakdown,
    technician_workload,
)

BASE = datetime(2026, 12, 1, 9, 0, 0)


def record(hours: float, status: str = "Completed", technician: str = "Alice", cost: float = 100.0) -> RepairRecord:
    return RepairRecord(
        work_order_id=f"wo-{hours}-{status}",
        request_id="req-1",
        technician_name=technician,
        created_at=BASE,
        completed_at=BASE + timedelta(hours=hours) if status in {"Completed", "Delivered"} else None,
        labor_cost=cost,
        parts_cost=0.0,
        status=status,
    )


def test_mttr_uses_completed_orders_only():
    assert mttr_hours([record(2), record(4), record(0, "InProgress")]) == 3.0


def test_sla_compliance_counts_within_target():
    assert sla_compliance([record(24), record(96)]) == 50.0


def test_average_repair_cost():
    assert average_repair_cost([record(1, cost=100), record(2, cost=300)]) == 200.0


def test_technician_workload_groups_orders():
    workload = technician_workload([record(2, technician="Alice"), record(4, technician="Bob")])
    assert [item["technician"] for item in workload] == ["Alice", "Bob"]
    assert workload[0]["workOrders"] == 1


def test_status_breakdown_is_sorted():
    assert status_breakdown([record(1), record(2, "InProgress")]) == {
        "Completed": 1,
        "InProgress": 1,
    }
