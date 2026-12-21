# -*- coding: utf-8 -*-
"""S4.7 demo scenario for ServiceFlow (stdlib only).

Runs the backend happy path through the public HTTP API:
  1. Administrator signs in and ensures customer/equipment (reuses S2.5 demo data
     when present, otherwise creates it with fixed G5 Idempotency-Keys).
  2. Creates a service request, triages it, creates a work order.
  3. Starts diagnosis, adds and finalizes a diagnostic protocol.
  4. Creates estimate v1, adds Labor/Part items, submits, completes diagnosis;
     rejects the version and creates v2, which is approved.
  5. Verifies the work order is Approved and the request Accepted.

Re-running against the same database replays the G5 idempotent creates and
stops at the first already-applied step.

Environment variables:
  SERVICEFLOW_URL       API base URL (default: http://localhost:5080)
  SERVICEFLOW_USER      administrator user name (default: admin)
  SERVICEFLOW_PASSWORD  password (required)
"""

import http.cookiejar
import json
import os
import sys
import urllib.error
import urllib.request

BASE_URL = os.environ.get("SERVICEFLOW_URL", "http://localhost:5080").rstrip("/")
USER_NAME = os.environ.get("SERVICEFLOW_USER", "admin")
PASSWORD = os.environ.get("SERVICEFLOW_PASSWORD")

DEMO_MARKER = "S4.7 demo scenario"
CATEGORY_BODY = {"parentId": None, "code": "DEMO-LAPTOP", "name": "Demo laptops"}
CATEGORY_KEY = "s25-demo-category-v1"
MODEL_BODY = {
    "categoryId": None,
    "manufacturer": "DemoTech",
    "modelName": "DT-15",
    "specifications": "{\"note\":\"S2.5 demo model\"}",
}
MODEL_KEY = "s25-demo-model-v1"
CUSTOMER_BODY = {
    "name": "Demo Customer LLC",
    "contactPerson": "Ivan Demo",
    "phone": "+7-000-000-00-00",
    "email": "demo-customer@example.test",
    "address": "Demo street 1",
}
CUSTOMER_KEY = "s25-demo-customer-v1"
ASSET_BODY = {
    "customerId": None,
    "equipmentModelId": None,
    "name": "Demo laptop 01",
    "manufacturer": "DemoTech",
    "modelName": "DT-15",
    "serialNumber": "DEMO-SN-0001",
    "purchasedOn": "2025-01-15",
    "warrantyUntil": "2027-01-15",
    "location": "Demo office",
    "specifications": "S2.5 demo asset",
}
ASSET_KEY = "s25-demo-asset-v1"
PART_BODY = {"sku": "DEMO-PART-0001", "name": "Demo cooler fan", "unit": "pcs", "unitPrice": 333.333}
PART_KEY = "s47-demo-part-v1"


def fail(message, payload=None):
    print("ERROR: " + message, file=sys.stderr)
    if payload is not None:
        try:
            print(json.dumps(payload, ensure_ascii=False, indent=2), file=sys.stderr)
        except (TypeError, ValueError):
            print(payload, file=sys.stderr)
    sys.exit(1)


jar = http.cookiejar.CookieJar()
opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))
csrf_token = None


def refresh_csrf():
    global csrf_token
    status, _, payload = request("GET", "/api/v1/auth/csrf")
    if status != 200 or not isinstance(payload, dict) or "token" not in payload:
        fail(f"GET /api/v1/auth/csrf: HTTP {status}", payload)
    csrf_token = payload["token"]


def request(method, path, body=None, key=None):
    headers = {"Accept": "application/json"}
    data = None
    if body is not None:
        data = json.dumps(body).encode("utf-8")
        headers["Content-Type"] = "application/json"
    if key is not None:
        headers["Idempotency-Key"] = key
    if method not in ("GET", "HEAD") and csrf_token:
        headers["X-CSRF-TOKEN"] = csrf_token
    req = urllib.request.Request(BASE_URL + path, data=data, headers=headers, method=method)
    try:
        with opener.open(req, timeout=30) as response:
            raw = response.read().decode("utf-8")
            return response.status, dict(response.headers), (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as error:
        raw = error.read().decode("utf-8", "replace")
        try:
            parsed = json.loads(raw) if raw else None
        except ValueError:
            parsed = raw
        return error.code, dict(error.headers), parsed


def post_or_stop(path, body, allowed=(200, 201)):
    """POST with a fresh CSRF token; returns (status, payload)."""
    refresh_csrf()
    status, _, payload = request("POST", path, body)
    if status not in allowed:
        fail(f"POST {path}: HTTP {status}", payload)
    return status, payload


def get_technician():
    status, _, payload = request("GET", "/api/v1/technicians")
    if status != 200 or not isinstance(payload, list):
        fail(f"GET /api/v1/technicians: HTTP {status}. Create a Technician user in the target environment first.", payload)
    for item in payload:
        if item.get("displayName"):
            return item
    fail("GET /api/v1/technicians: no technician user exists in the target environment.")


def create(path, body, key, label):
    refresh_csrf()
    status, headers, payload = request("POST", path, body, key)
    if status in (200, 201) and isinstance(payload, dict) and "id" in payload:
        replayed = any(str(name).lower() == "idempotency-replayed" for name in headers)
        print(f"{label}: {payload['id']}" + (" (replayed)" if replayed else ""))
        return payload
    fail(f"{label}: HTTP {status}", payload)


def main():
    if not PASSWORD:
        fail("SERVICEFLOW_PASSWORD is required")

    refresh_csrf()
    status, _, payload = request(
        "POST",
        "/api/v1/auth/login",
        {"userName": USER_NAME, "password": PASSWORD, "rememberMe": True},
    )
    if status != 200:
        fail(f"POST /api/v1/auth/login: HTTP {status}", payload)
    refresh_csrf()
    status, _, payload = request("GET", "/api/v1/auth/me")
    if status != 200:
        fail(f"GET /api/v1/auth/me: HTTP {status}", payload)
    print(f"Signed in as {USER_NAME}")

    category = create("/api/v1/equipment/categories", CATEGORY_BODY, CATEGORY_KEY, "Category")
    model = create(
        "/api/v1/equipment/models",
        dict(MODEL_BODY, categoryId=category["id"]),
        MODEL_KEY,
        "Model",
    )
    customer = create("/api/v1/customers", CUSTOMER_BODY, CUSTOMER_KEY, "Customer")
    asset = create(
        "/api/v1/assets",
        dict(ASSET_BODY, customerId=customer["id"], equipmentModelId=model["id"]),
        ASSET_KEY,
        "Asset",
    )
    status, _, parts = request("GET", "/api/v1/parts")
    if status != 200:
        fail(f"GET /api/v1/parts: HTTP {status}", parts)
    part_item = next((item for item in parts if item.get("sku") == PART_BODY["sku"]), None)
    if part_item is None:
        refresh_csrf()
        status, _, part_item = request("POST", "/api/v1/parts", PART_BODY, PART_KEY)
        if status not in (200, 201):
            fail(f"POST /api/v1/parts: HTTP {status}", part_item)
        print(f"Part: {part_item['id']}")
    else:
        print(f"Part: {part_item['id']} (reused)")

    refresh_csrf()
    status, _, request_payload = request(
        "POST",
        "/api/v1/requests",
        {
            "customerId": customer["id"],
            "assetId": asset["id"],
            "description": DEMO_MARKER,
            "priority": "Normal",
        },
        key="s47-demo-request",
    )
    if status not in (200, 201):
        fail(f"POST /api/v1/requests: HTTP {status}", request_payload)
    request_id = request_payload["id"]
    print(f"Request: {request_id} ({request_payload['number']})")

    status, payload = post_or_stop(f"/api/v1/requests/{request_id}/triage", {}, allowed=(200, 409))
    if status == 409:
        print("Request already triaged: the demo run was applied earlier to this database.")
        return

    technician = get_technician()
    print(f"Technician: {technician['id']} ({technician['displayName']})")
    refresh_csrf()
    status, _, order = request(
        "POST",
        "/api/v1/work-orders",
        {"serviceRequestId": request_id, "technicianId": technician["id"]},
        key="s47-demo-work-order",
    )
    if status not in (200, 201):
        fail(f"POST /api/v1/work-orders: HTTP {status}", order)
    work_order_id = order["id"]
    print(f"Work order: {work_order_id} ({order['number']})")

    post_or_stop(f"/api/v1/work-orders/{work_order_id}/diagnosis/start", {})

    _, diagnostic = post_or_stop(
        f"/api/v1/work-orders/{work_order_id}/diagnostics",
        {"faultCategory": "SSD", "conclusion": "Bad sectors", "complexity": "Medium", "estimatedHours": 1.5},
    )
    print(f"Diagnostic draft: {diagnostic['id']}")
    _, finalized = post_or_stop(f"/api/v1/diagnostics/{diagnostic['id']}/finalize", {})
    print(f"Diagnostic finalized: isFinal={finalized['isFinal']}")

    _, estimate = post_or_stop(f"/api/v1/work-orders/{work_order_id}/estimates", {})
    print(f"Estimate v{estimate['version']}: {estimate['id']}")

    _, after_labor = post_or_stop(
        f"/api/v1/estimates/{estimate['id']}/items",
        {"kind": "Labor", "description": "Diagnostics", "quantity": 1, "unitPrice": 1000.005},
    )
    _, after_part = post_or_stop(
        f"/api/v1/estimates/{estimate['id']}/items",
        {"kind": "Part", "description": "Cooler fan", "quantity": 2, "unitPrice": 333.333, "partId": part_item["id"]},
    )
    print(f"Estimate v1 totals: labor={after_part['laborTotal']} parts={after_part['partsTotal']} total={after_part['total']}")
    _, submitted = post_or_stop(f"/api/v1/estimates/{estimate['id']}/submit", {})
    print(f"Estimate v1 submitted: {submitted['status']}")

    _, completed = post_or_stop(f"/api/v1/work-orders/{work_order_id}/diagnosis/complete", {})
    print(f"Diagnosis completed: status={completed['status']} diagnosis={completed['diagnosis']}")

    _, rejected = post_or_stop(f"/api/v1/estimates/{estimate['id']}/reject", {"reason": "Too expensive"})
    print(f"Estimate v1 rejected: {rejected['status']}")

    _, estimate2 = post_or_stop(f"/api/v1/work-orders/{work_order_id}/estimates", {})
    print(f"Estimate v{estimate2['version']}: {estimate2['id']}")
    post_or_stop(
        f"/api/v1/estimates/{estimate2['id']}/items",
        {"kind": "Labor", "description": "Diagnostics", "quantity": 1, "unitPrice": 500},
    )
    post_or_stop(
        f"/api/v1/estimates/{estimate2['id']}/items",
        {"kind": "Part", "description": "Cooler fan", "quantity": 1, "unitPrice": 200, "partId": part_item["id"]},
    )
    post_or_stop(f"/api/v1/estimates/{estimate2['id']}/submit", {})
    _, approved = post_or_stop(f"/api/v1/estimates/{estimate2['id']}/approve", {})
    print(f"Approved estimate v{approved['version']}: total={approved['total']} {approved['currency']}")

    status, _, orders = request("GET", "/api/v1/work-orders?page=1&pageSize=100")
    if status != 200:
        fail(f"GET /api/v1/work-orders: HTTP {status}", orders)
    final_order = next(item for item in orders if item["id"] == work_order_id)
    status, _, requests = request("GET", "/api/v1/requests?page=1&pageSize=100")
    if status != 200:
        fail(f"GET /api/v1/requests: HTTP {status}", requests)
    final_request = next(item for item in requests if item["id"] == request_id)
    print(
        f"Final: work order status={final_order['status']} estimateDecision={final_order['estimateDecision']} "
        f"laborCost={final_order['laborCost']} partsCost={final_order['partsCost']} totalCost={final_order['totalCost']}; "
        f"request status={final_request['status']}"
    )
    if final_order["status"] != "Approved" or final_request["status"] != "Accepted":
        fail("Demo scenario did not reach Approved/Accepted")
    if float(final_order["totalCost"]) != 700.0:
        fail(f"Unexpected totalCost {final_order['totalCost']}")
    print("S4.7 demo scenario is ready.")


if __name__ == "__main__":
    main()
