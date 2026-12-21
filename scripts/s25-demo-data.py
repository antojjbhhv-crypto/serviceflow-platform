# -*- coding: utf-8 -*-
"""S2.5 demo data loader for ServiceFlow (stdlib only).

Creates a small, idempotent demo dataset through the public HTTP API:
  * catalog category and model (Administrator only);
  * customer;
  * equipment (Asset) linked to that customer and model.

Every create command uses a fixed G5 Idempotency-Key, so running the script
again replays the stored 201 response instead of creating duplicates.

Environment variables:
  SERVICEFLOW_URL       API base URL (default: http://localhost:5080)
  SERVICEFLOW_USER      user name (default: admin)
  SERVICEFLOW_PASSWORD  password (required)

Usage (after `docker compose up` or a local API run):
  python scripts/s25-demo-data.py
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

CATEGORY_BODY = {
    "parentId": None,
    "code": "DEMO-LAPTOP",
    "name": "Demo laptops",
}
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


def fail(message, response_body=None):
    print("ERROR: " + message, file=sys.stderr)
    if response_body:
        try:
            parsed = json.loads(response_body)
            print(json.dumps(parsed, ensure_ascii=False, indent=2), file=sys.stderr)
        except ValueError:
            print(response_body, file=sys.stderr)
    sys.exit(1)


jar = http.cookiejar.CookieJar()
opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))
csrf_token = None


def request(method, path, body=None, key=None, use_csrf=True):
    url = BASE_URL + path
    data = None
    headers = {"Accept": "application/json"}

    if body is not None:
        data = json.dumps(body).encode("utf-8")
        headers["Content-Type"] = "application/json"

    if key is not None:
        headers["Idempotency-Key"] = key

    if use_csrf and method not in ("GET", "HEAD") and csrf_token:
        headers["X-CSRF-TOKEN"] = csrf_token

    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with opener.open(req, timeout=30) as response:
            raw = response.read().decode("utf-8")
            return response.status, dict(response.headers), (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as error:
        raw = error.read().decode("utf-8", "replace")
        return error.code, dict(error.headers), raw


def create(path, body, key, label):
    status, headers, payload = request("POST", path, body, key)
    if status == 201 or status == 200:
        if not isinstance(payload, dict) or "id" not in payload:
            fail(f"{label}: response has no id (HTTP {status})", json.dumps(payload))
        replayed = any(str(name).lower() == "idempotency-replayed" for name in headers)
        suffix = " (replayed)" if replayed else ""
        print(f"{label}: {payload['id']}{suffix}")
        return payload
    fail(f"{label}: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))


def main():
    global csrf_token

    if not PASSWORD:
        fail("SERVICEFLOW_PASSWORD is required")

    status, _, payload = request("GET", "/api/v1/auth/csrf", use_csrf=False)
    if status != 200 or not isinstance(payload, dict) or "token" not in payload:
        fail(f"CSRF token: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))
    csrf_token = payload["token"]

    status, _, payload = request(
        "POST",
        "/api/v1/auth/login",
        {"userName": USER_NAME, "password": PASSWORD, "rememberMe": True},
    )
    if status != 200:
        fail(f"login: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))

    # Sign-in rotates the antiforgery identity, so a fresh token is required
    # before the first authenticated write (the web client does the same).
    status, _, payload = request("GET", "/api/v1/auth/csrf", use_csrf=False)
    if status != 200 or not isinstance(payload, dict) or "token" not in payload:
        fail(f"CSRF token after login: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))
    csrf_token = payload["token"]

    status, _, payload = request("GET", "/api/v1/auth/me", use_csrf=False)
    if status != 200:
        fail(f"auth/me: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))
    print(f"Signed in as {USER_NAME}")

    category = create("/api/v1/equipment/categories", CATEGORY_BODY, CATEGORY_KEY, "Category")

    model_body = dict(MODEL_BODY, categoryId=category["id"])
    model = create("/api/v1/equipment/models", model_body, MODEL_KEY, "Model")

    customer = create("/api/v1/customers", CUSTOMER_BODY, CUSTOMER_KEY, "Customer")

    asset_body = dict(ASSET_BODY, customerId=customer["id"], equipmentModelId=model["id"])
    asset = create("/api/v1/assets", asset_body, ASSET_KEY, "Asset")

    status, _, payload = request("GET", f"/api/v1/assets/{asset['id']}", use_csrf=False)
    if status != 200:
        fail(f"GET asset: HTTP {status}", payload if isinstance(payload, str) else json.dumps(payload))
    print(f"Verified: asset {payload['id']} status={payload['status']} customer={payload['customerName']}")
    print("S2.5 demo data is ready.")


if __name__ == "__main__":
    main()
