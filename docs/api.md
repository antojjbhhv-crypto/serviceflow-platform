# REST API (v0.1)

Base path: `/api/v1`. All routes except login/CSRF/health require an authenticated cookie session. Write requests require `X-CSRF-TOKEN` from `GET /api/v1/auth/csrf`.

## Auth

| Method | Route | Notes |
|---|---|---|
| GET | `/auth/csrf` | Returns `{ token }` and sets the antiforgery cookie |
| POST | `/auth/login` | `{ userName, password, rememberMe }` |
| POST | `/auth/logout` | |
| GET | `/auth/me` | Current user and roles |

## Dashboard

`GET /dashboard` → customers, assets, open requests, active/completed work orders, total repair cost.

## Customers

| Method | Route | Roles |
|---|---|---|
| GET | `/customers?search=&page=&pageSize=` | staff |
| POST | `/customers` | Administrator, Dispatcher |
| PUT | `/customers/{id}` | Administrator, Dispatcher |
| POST | `/customers/{id}/status?active=true|false` | Administrator, Dispatcher |

## Equipment

| Method | Route | Roles |
|---|---|---|
| GET | `/assets?customerId=&page=&pageSize=` | staff |
| POST | `/assets` | Administrator, Dispatcher |

## Service requests

| Method | Route | Roles |
|---|---|---|
| GET | `/requests?status=&search=&page=&pageSize=` | staff |
| POST | `/requests` (optional `customerContactId`) | Administrator, Dispatcher |
| POST | `/requests/{id}/triage` | Administrator, Dispatcher |
| POST | `/requests/{id}/accept` | Administrator, Dispatcher |
| POST | `/requests/{id}/reject` (body `{ "reason": "..." }`) | Administrator, Dispatcher |
| POST | `/requests/{id}/start` | Administrator, Dispatcher, Technician |
| POST | `/requests/{id}/resolve` | Administrator, Dispatcher, Technician |
| POST | `/requests/{id}/close` (body `{ "reason": "..." }`) | Administrator, Dispatcher |
| POST | `/requests/{id}/reopen` (body `{ "reason": "..." }`) | Administrator, Dispatcher |

Create body:

```json
{
  "customerId": "…",
  "assetId": "…",
  "description": "Does not power on",
  "priority": "High"
}
```

## Work orders

| Method | Route | Roles |
|---|---|---|
| GET | `/work-orders?status=&page=&pageSize=` | staff |
| POST | `/work-orders` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/diagnosis/start` | Administrator, Dispatcher, Technician |
| POST | `/work-orders/{id}/diagnosis` | Administrator, Dispatcher, Technician |
| POST | `/work-orders/{id}/estimate/approve` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/estimate/reject` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/schedule` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/start` | Administrator, Dispatcher, Technician |
| POST | `/work-orders/{id}/complete` | Administrator, Dispatcher, Technician |
| POST | `/work-orders/{id}/quality/pass` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/quality/fail` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/deliver` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/cancel` | Administrator, Dispatcher, Manager |

Diagnosis body:

```json
{ "diagnosis": "Faulty SSD", "laborCost": 1500, "partsCost": 4500 }
```

Schedule body:

```json
{ "technicianId": "…", "technicianName": "Demo Technician", "scheduledAt": "2026-12-15T09:00:00Z" }
```

Complete body:

```json
{ "repairResult": "SSD replaced, data migrated", "warrantyDays": 90 }
```

Quality fail body (S7.1, mandatory):

```json
{ "reason": "Board still flickers" }
```

`POST /work-orders/{id}/quality/fail` requires a non-empty `reason` (1..1000 chars after trim): empty/missing → `400` `REWORK_REASON_REQUIRED`; the work order must be in `QualityCheck`, otherwise `409`. The reason is stored in `work_orders.rework_reason` and exposed as `WorkOrderDto.reworkReason`, written to audit `workorder.quality.rework`, and kept through `Rework → InProgress → Completed → Delivered`. Role: Administrator/Dispatcher (owner decision 2026-12-17; Technician/Manager are rejected).

Cancellation body:

```json
{
  "reason": "Customer declined repair",
  "initiator": "CUSTOMER",
  "reasonCode": "CUSTOMER_DECLINED"
}
```

`initiator` is `SERVICE_CENTER` or `CUSTOMER`; `reasonCode` is `DUPLICATE`, `NOT_REPAIRABLE`, `CUSTOMER_DECLINED`, `PARTS_UNAVAILABLE` or `OTHER`. Defaults for omitted values are `SERVICE_CENTER` and `OTHER`. Dispatcher/Administrator may cancel before `started_at`; cancellation after start and cancellation of `COMPLETED` orders require the `Manager` role. `CUSTOMER` cancellation closes the linked request; `SERVICE_CENTER` cancellation returns it to `TRIAGED`; cancelling a `RESOLVED` request closes it. The public route rejects `SYSTEM`. SYSTEM-initiated cancellation is a trusted internal command (`CancelWorkOrderBySystemAsync`), available only to the dedicated persisted system actor seeded by migration `20261217180000_S72SystemActor` (`system`, no password, no roles, no branch) and only while the repair has not started (`started_at IS NULL`); it returns the linked request to `TRIAGED` and is not exposed through HTTP. Cancellation response fields include `cancelInitiator`, `cancelReasonCode`, `cancelReason`, `cancelledBy` and `cancelledAt`.

Invalid transitions return `409` with the standard error shape.

## Diagnostic protocols (S4.2)

| Method | Route | Roles |
|---|---|---|
| GET | `/work-orders/{id}/diagnostics` | staff |
| POST | `/work-orders/{id}/diagnostics` | Administrator, Dispatcher, Technician (assigned work order) |
| GET | `/diagnostics/{id}` | staff |
| POST | `/diagnostics/{id}/finalize` | Administrator, Dispatcher, Technician (assigned work order) |
| POST | `/work-orders/{id}/diagnosis/complete` | Administrator, Dispatcher, Technician (assigned work order) |

`POST /work-orders/{id}/diagnostics` creates a draft protocol while the work order is in `Diagnosis`. Body (all fields except `faultCategory`/`conclusion` optional):

```json
{ "faultCategory": "SSD", "conclusion": "Bad sectors", "complexity": "Medium", "estimatedHours": 1.5 }
```

`POST /diagnostics/{id}/finalize` fixes the protocol as final; the same body may supply or replace content (final protocols require a non-empty `faultCategory` and `conclusion`). Only one final diagnostic per work order exists (`ux_diagnostics_final_per_work_order`); a final protocol is read-only and repeated finalization returns `409`. `POST /work-orders/{id}/diagnosis/complete` implements the M2 `CompleteDiagnosis` precondition: the work order is in `Diagnosis`, a final diagnostic exists, and the latest estimate version is `PendingApproval`; the order moves to `AwaitingApproval` with its `diagnosis` text taken from the final protocol, the request moves to `WaitingCustomer`, and no costs are invented (approval copies estimate totals). The legacy `POST /work-orders/{id}/diagnosis` body with `laborCost`/`partsCost` remains unchanged.

## Versioned estimates (S4.1, G1/G9 partial)

| Method | Route | Roles |
|---|---|---|
| GET | `/work-orders/{id}/estimates` | Administrator, Dispatcher, Technician, Manager, Customer (own customer account) |
| GET | `/work-orders/{id}/estimates/latest` | same as above |
| POST | `/work-orders/{id}/estimates` | Administrator, Dispatcher, Technician (assigned work order) |
| GET | `/estimates/{id}` | same as above |
| POST | `/estimates/{id}/items` | Administrator, Dispatcher, Technician (assigned work order) |
| DELETE | `/estimates/{id}/items/{itemId}` | Administrator, Dispatcher, Technician (assigned work order) |
| POST | `/estimates/{id}/submit` | Administrator, Dispatcher, Technician (assigned work order) |
| POST | `/estimates/{id}/approve` | Administrator, Customer (own customer account) |
| POST | `/estimates/{id}/reject` | Administrator, Customer (own customer account) |
| POST | `/estimates/{id}/decline` | Administrator, Customer (own customer account) |

A draft is created on a work order in `Diagnosis` or `AwaitingApproval` with `version = max(version) + 1` (1, 2, …). A `Draft` version is the only editable one; it accepts `Labor`, `Part` and `Extra` items. `Part` items require `partId`. Line totals are `round(quantity * unitPrice, 2)` half-up and `total = laborTotal + partsTotal + extraTotal` (sum of rounded lines). Item body:

```json
{ "kind": "Part", "description": "Cooler fan", "quantity": 2, "unitPrice": 333.333, "partId": "…" }
```

`POST /estimates/{id}/submit` moves the version to `PendingApproval` (at least one item). Customer decisions: `approve` marks the version `Approved` (records `approvedBy`/`approvedAt`, copies totals into the work order, moves it to `Approved`, request to `Accepted`), `reject` marks only this version `Rejected` (work order stays `AwaitingApproval`), `decline` rejects the version, moves the work order to `Rejected` and closes the request. Versions are unique per `(workOrderId, version)`; only one `Approved` version per work order is allowed (partial unique index). After `Approved` the version is immutable and no new versions are created (EST-06, EST-11). Rejected versions stay in history. G9 (D-09: taxes, `validUntil` rules, currency list) remains open; the legacy `POST /work-orders/{id}/estimate/approve|reject` routes are unchanged and remain available.

## Parts and reservations

| Method | Route | Roles |
|---|---|---|
| GET | `/parts` | staff |
| POST | `/parts` | Administrator, Dispatcher |
| GET | `/reservations?workOrderId=` | staff |
| POST | `/work-orders/{id}/reservations` | staff |
| POST | `/reservations/{id}/release` | staff |

Reserve body:

```json
{ "partId": "…", "quantity": 1 }
```

The API calls the 1C mock with `requestId` derived from the work order, SKU and reservation id, so a retry of the same reservation does not reserve twice.

## Audit

`GET /audit?page=&pageSize=` — Administrator, Manager. Every audit row carries `requestId` (the request trace id, 32 hex chars, or a generated 32-char identifier when no trace is active) and `audit_logs` is append-only at the database level: UPDATE and DELETE are rejected by the trigger `trg_audit_logs_append_only` (SQLSTATE 55000, S8.2).

## Scheduling: appointments (S5.1)

| Method | Route | Roles |
|---|---|---|
| GET | `/appointments?workOrderId=` | staff |
| GET | `/appointments/{id}` | staff |
| POST | `/work-orders/{id}/appointments` | Administrator, Dispatcher |
| PUT | `/appointments/{id}` | Administrator, Dispatcher |
| POST | `/appointments/{id}/cancel` | Administrator, Dispatcher |
| POST | `/work-orders/{id}/schedule/appointment` | Administrator, Dispatcher |

Appointment body (`POST`): `{ "technicianId": "…", "startsAt": "2026-12-20T08:00:00Z", "endsAt": "2026-12-20T09:00:00Z", "note": "Morning visit" }`. `PUT /appointments/{id}` accepts `{ "startsAt", "endsAt", "note" }`. Rules: the work order must be active (not `Delivered`/`Cancelled`/`Rejected`); `technicianId` must equal the technician assigned to the work order; `endsAt > startsAt`; intervals are half-open `[startsAt, endsAt)`, so adjacent appointments do not overlap; for one technician no two appointments in `Planned`/`Confirmed` may overlap — the application checks first and the PostgreSQL exclusion constraint `ex_appointments_technician_active` (`EXCLUDE USING gist (technician_id WITH =, tstzrange(starts_at, ends_at, '[)') WITH &&) WHERE status IN ('Planned','Confirmed')`, requires `btree_gist`) is the final guard, mapped to `409` (`23P01`). `Cancelled` is terminal: cancelling again or rescheduling a cancelled appointment returns `409`. `POST /work-orders/{id}/schedule/appointment` (`{ "scheduledAt": "…" }`) implements the M2 §11.7 `ScheduleWork` precondition: the work order is `Approved` or `WaitingParts`, the technician is assigned, and an appointment in `Planned`/`Confirmed` for this work order and technician contains `scheduledAt` (`startsAt <= scheduledAt < endsAt`); the order moves to `Scheduled` with the same request/status pair. The legacy `POST /work-orders/{id}/schedule` body (`technicianId`, `technicianName`, `scheduledAt`) is unchanged. S5.4 (buffers, travel time, D-07/D-08) remains blocked by G8 and is not implemented.

## Work time records (S5.2, G16)

| Method | Route | Roles |
|---|---|---|
| GET | `/work-orders/{id}/work-logs` | staff |
| GET | `/work-logs/{id}` | staff |
| POST | `/work-orders/{id}/work-logs/start` | Administrator, Dispatcher, Technician (assigned work order) |
| POST | `/work-orders/{id}/work-logs/stop` | Administrator, Dispatcher, Technician (assigned work order) |

`POST /work-orders/{id}/work-logs/start` (optional body `{ "comment": "…" }`, up to 1000 chars) opens a record for the technician assigned to the work order: `startedAt` = current UTC time, `endedAt = null`, `minutes = null`. Allowed only while the work order is `InProgress` or `Rework`, a technician is assigned, and no open record exists for that technician and work order (otherwise `409`); the acting technician must be the assigned one (G15-X11). `POST /work-orders/{id}/work-logs/stop` closes the open record: `endedAt` = current UTC time and `minutes = floor((endedAt - startedAt) / 60s)` are calculated by the server — manual minutes input and editing are not accepted. If no open record exists for the assigned technician, the route returns `404`. `minutes` is never writable through the API. WorkLog is a child of `WorkOrder`; interval overlaps are not checked in S5.2 (G8/D-08 remains open). DB CHECKs (`ck_work_logs_state`, `ck_work_logs_minutes_non_negative`) reject inconsistent open/closed rows; see ER §4.4.1 (G16 amendment, rev 5.2.2).

## Versioned estimates (S4.1–S4.2) and G9 terms

`POST /work-orders/{id}/estimates` (Administrator, Dispatcher, Technician) creates the next DRAFT version; the optional body accepts `{ "currency": "EUR", "taxRate": 19, "validUntil": "2026-12-31" }`. G9 rules: `currency` is chosen from the allowlist `RUB, USD, EUR, CNY, KZT, BYN, UAH, TRY, GBP` and defaults to `EUR`; it is fixed for the version. `taxRate` is a percent 0..100 (default 0); `tax_amount = round(total * taxRate / 100, 2)` (half-up), `total_with_tax = total + tax_amount`. `total` (without tax) is applied to the work order on approval. `PUT /estimates/{id}/terms` (`{ "taxRate": 19, "validUntil": null }`, same roles) changes tax rate and validity date only while the version is `Draft`; `validUntil` must not be in the past and at most 365 days ahead at set time. Approving or rejecting a `PendingApproval` version whose `validUntil` is earlier than today returns `409` with `ESTIMATE_EXPIRED`; a new version is required. After `Approved` no new versions are created (EST-11). `EstimateDto` includes `taxRate`, `taxAmount`, `totalWithTax`, `validUntil`. See ER §4.4.3 (G9 amendment, rev 5.2.4).

## Repair tasks (S5.3, G15)

| Method | Route | Roles |
|---|---|---|
| GET | `/work-orders/{id}/repair-tasks` | staff |
| GET | `/repair-tasks/{id}` | staff |
| POST | `/work-orders/{id}/repair-tasks` | Administrator, Dispatcher, Technician (assigned work order) |
| PUT | `/repair-tasks/{id}` | Administrator, Dispatcher, Technician (assigned work order) |
| POST | `/repair-tasks/{id}/start` | Technician (assigned work order) |
| POST | `/repair-tasks/{id}/complete` | Technician (assigned work order) |
| POST | `/repair-tasks/{id}/cancel` | Administrator, Dispatcher, Manager |

Body `POST`: `{ "description": "Replace fan", "plannedHours": 1.5 }`; `PUT`: the same fields; `POST …/cancel`: `{ "reason": "…" }` (required, 1–1000 chars after trim). `RepairTaskDto`: `id`, `workOrderId`, `description`, `plannedHours`, `actualHours` (null in v1), `status` (`PLANNED`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED`), `createdAt`, `clientKey`. `AddRepairTask` creates a task in `PLANNED`; it is rejected with `409` while the work order is `QualityCheck`, `Completed`, `Delivered`, `Cancelled` or `Rejected` and allowed in all other work-order statuses (`Draft`, `Diagnosis`, `AwaitingApproval`, `Approved`, `WaitingParts`, `Scheduled`, `InProgress`, `Rework`). `PUT` changes only `description`/`plannedHours`, only while the task is `PLANNED` and the work order is not in the five rejected statuses. `Start` (`PLANNED → IN_PROGRESS`) and `Complete` (`IN_PROGRESS → COMPLETED`) are allowed only to the technician assigned to the work order and only while the work order is `InProgress` (in `Rework` the order must pass `StartRework` first). `Complete`/`Start` on a terminal task returns `409` with `TERMINAL_STATE`; a wrong transition returns `409` with `INVALID_STATE` and `current_status`/`expected_target_status`/`allowed_commands` in the message. The work order cannot move to `QualityCheck`/`Completed`/`Delivered` while `PLANNED`/`IN_PROGRESS` repair tasks exist; cancelling or rejecting the order cancels its open tasks in the same transaction with the system codes `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED` (audit row attributed to the persisted system actor, `system_code` in details). `RepairTask-Key` (optional header, 16–128 visible ASCII except comma): `POST` with the same key and same content returns `200` with the existing task and creates no second audit/outbox row; different content with the same key returns `409` (`REPAIR_TASK_KEY_CONFLICT`); the key is scoped to one work order. Without the header the command is an ordinary create. G5 `Idempotency-Key` is not extended to this route. See ER §4.4.2 (G15 RepairTask amendment, rev 5.2.3).

## In-system notifications (S8.1)

| Method | Route | Roles |
|---|---|---|
| GET | `/notifications?unreadOnly=&page=&pageSize=` | any authenticated user (own notifications only) |
| POST | `/notifications/{id}/read` | recipient only |

`notifications` is an event display, not a source of truth (ER). Created in the same transaction as the business command: `estimate.submitted` → users linked to the customer account (`customer_user_accounts`); `estimate.approved`, `estimate.rejected`, `repair.declined` → the technician assigned to the work order. `readAt` is set once by the recipient; marking read is idempotent; another user receives `403`, unknown id `404`. Email/external channels are not implemented (first version is in-system only).

## Demo scenario (S4.7)

`python scripts/s4-demo-scenario.py` (with `SERVICEFLOW_URL`, `SERVICEFLOW_USER`, `SERVICEFLOW_PASSWORD`) runs the backend happy path through the public API: customer/asset (reusing S2.5 demo data), request → triage → work order (requires an existing Technician user), diagnosis start → diagnostic draft → finalize, estimate v1 → items → submit → complete diagnosis → reject version → v2 → items → submit → approve, then verifies the work order is `Approved` and the request is `Accepted` with totals copied (`500 + 200 = 700`). Re-running replays G5 idempotent creates and stops at the first already-applied step (request already triaged).

## Errors

```json
{
  "error": {
    "code": "conflict",
    "message": "Work order WO-… cannot transition from Draft.",
    "traceId": "…"
  }
}
```

`400` validation, `401` unauthenticated, `403` role/CSRF, `404` not found, `409` invalid transition, `503` idempotency/concurrency.

## Analytics

GET /analytics/v1/dashboard, /repairs, /sla, /technicians, /parts-consumption are served by the Python service. When ANALYTICS_API_KEY is configured, every analytics request must send X-Analytics-Key. The health endpoint stays public.

## Health, rate limiting and OpenAPI (S8.4)

| Method | Route | Notes |
|---|---|---|
| GET | `/health` | Liveness probe without dependencies; always `200 Healthy` while the process is up |
| GET | `/health/live` | Same liveness probe (Kubernetes-style alias) |
| GET | `/health/ready` | Readiness probe: runs the `database` health check; `200 Healthy` when PostgreSQL answers `SELECT 1`, otherwise `503 Unhealthy` |
| GET | `/openapi/v1.json` | Complete OpenAPI 3.1 document |

- **Rate limiting**: the global limiter applies to every `/api/*` request and uses a fixed window partitioned by the authenticated user id (`ClaimTypes.NameIdentifier`) or, for anonymous requests, by the client IP address. Defaults are `RateLimiting:Api:PermitLimit = 600` requests per `RateLimiting:Api:WindowSeconds = 60` seconds. `/api/v1/auth/login` is excluded from the global limiter and uses its own per-IP policy (`RateLimiting:Login:PermitLimit = 20`, `WindowSeconds = 60`). `/health*` and `/openapi/*` are never limited. A rejected request returns `429` with the unified error body `{ "error": { "code": "too_many_requests", "message": …, "traceId": … } }` and a `Retry-After` header (seconds). `RateLimiting:Enabled = false` disables the limiter (tests/local only).
- **OpenAPI**: `/openapi/v1.json` lists every mapped route (paths, methods, `operationId`, `summary`, `tags`), path parameters, the `Idempotency-Key` header on the G5 create endpoints, the optional `RepairTask-Key` header on `POST /work-orders/{id}/repair-tasks`, the required roles (`x-allowed-roles`: a list of roles, `authenticated` or `anonymous`), the security requirement (`cookieAuth`) and the `ApiErrorResponse` schema. `ApiContractTests` compares the document with the live `EndpointDataSource`: every mapped route must be documented and every documented operation must exist.

## Business numbers (G14)

- `ServiceRequest.number`: `SR-{YYYY}-{seq:000000}`; `WorkOrder.number`: `WO-{YYYY}-{seq:000000}`.
- `seq` is allocated atomically per entity kind and UTC year from `business_number_sequences` inside the creating transaction; numbers are unique and gap-tolerant.

## Service request closure and reopen (S3)

- `POST /requests/{id}/close` requires `{ "reason": "..." }` (1–1000 chars) and moves `Resolved → Closed`; `closed_at`/`closed_reason` are persisted and audited.
- `POST /requests/{id}/reopen` requires `{ "reason": "..." }` and moves `Closed → Triaged` keeping the existing `number`; `reopened_reason` is persisted, `closed_at`/`closed_reason` are cleared; the previous closure stays in `audit_logs`.
- `service_requests.customer_contact_id` is nullable; when supplied at creation it must be an active contact of the same customer.
