# Architecture

## Components

```text
Browser (React + TypeScript)
        |
        v
nginx (static UI, /api and /analytics reverse proxy)
        |
        +--> ASP.NET Core API (modular monolith)
        |       |-- Identity + CSRF + role policies
        |       |-- Equipment catalog
        |       |-- Operations: customers, assets, requests, work orders, parts, audit
        |       |-- G5 idempotency for create commands
        |       +--> PostgreSQL 18
        |       +--> 1C mock (HTTP/JSON) via IInventoryClient
        |
        +--> FastAPI analytics ---> PostgreSQL 18
                                      ^
                                      |
                                outbox worker
```

RabbitMQ is provisioned in Compose for the next step (event publication). The current worker drains the transactional outbox table and marks events as published; analytics reads operational tables.

## Backend layers

| Layer | Responsibility |
|---|---|
| `ServiceFlow.Domain` | Aggregates and invariants: `Customer`, `Asset`, `ServiceRequest`, `WorkOrder`, `Part`, `PartReservation`, status transitions. No infrastructure dependencies. |
| `ServiceFlow.Application` | Use cases (`OperationsService`, `EquipmentCatalogService`), DTOs, repository and 1C abstractions. |
| `ServiceFlow.Infrastructure` | EF Core mapping, migrations, repositories, Identity persistence, idempotency coordinator, outbox. |
| `ServiceFlow.Integration.OneC` | HTTP adapter implementing `IInventoryClient`; in-memory fallback when `OneC__BaseUrl` is empty. |
| `ServiceFlow.Api` | Minimal API endpoint groups, authentication, CSRF middleware, error shape, OpenAPI skeleton, cleanup hosted service. |

Dependencies point inward: Api → Application/Infrastructure/Integration; Infrastructure → Application/Domain; Application → Domain. Architecture tests enforce module boundaries.

## Transaction boundaries

- `ITransactionRunner` owns a single `READ COMMITTED` transaction for each write use case.
- Business changes, the audit row and the outbox event commit together.
- G5 idempotency wraps the two create endpoints with an advisory lock, fingerprint check, replay/conflict handling and a stored response.

## Status models

`ServiceRequest`: `New → Triaged → Accepted → InProgress → Resolved → Closed`; `Triaged/New → Rejected`; `InProgress ↔ WaitingCustomer/WaitingParts`.

`WorkOrder`: `Draft → Diagnosis → AwaitingApproval → Approved/Rejected → Scheduled → InProgress → QualityCheck → Completed → Delivered`; `QualityCheck → Rework → InProgress`; cancellation is a separate operation with a reason.

Transitions are enforced by aggregate methods and surface as `409 Conflict` when invalid.

## Security boundaries

- Cookie authentication (`ServiceFlow.Auth`) + antiforgery header `X-CSRF-TOKEN`.
- Role policies on every endpoint; Administrator, Dispatcher, Technician, WarehouseManager, Manager.
- The browser never talks to 1C directly.
- The 1C adapter has a configurable timeout (default 10 s) and `X-ServiceFlow-Token`; timeouts are retried with the same `requestId` and kept as `Timeout` until reconciliation (`reserved`/`partial`/`failed`).
