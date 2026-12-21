# 1C integration contract (rev 1 implementation)

The adapter is `ServiceFlow.Integration.OneC.OneCInventoryClient`. It calls an HTTP/JSON service; `onec-mock/` implements the same contract for offline development and tests. The real 1C:Enterprise 8.3 HTTP service must still be connected and verified against actual catalogs and documents; the mock does not prove production compatibility.

## Configuration

```text
OneC__BaseUrl=http://onec-mock:8080
OneC__Token=<shared secret>          # sent as X-ServiceFlow-Token
OneC__TimeoutSeconds=10              # 1..120, default 10
```

When `OneC__BaseUrl` is empty the API uses `InMemoryInventoryClient` (local demo only).

## Reserve — `POST /api/v1/reservations`

Request includes `requestId`, `payloadHash` (`sha256:<hex>` over the canonical payload), `workOrderId`, `warehouseId`, `items[{sku, quantity}]`. Response statuses: `reserved`, `partial`, `failed`, `timeout`; HTTP `409` means `requestId` was reused with another `payloadHash`; `401` means invalid/missing `X-ServiceFlow-Token`.

ServiceFlow behavior:
- `reserved` -> `PartReservation.Reserved`; parts cost is added.
- `partial` -> `PartReservation.Partial` with reserved quantity in the failure reason; partial external reservation is released as compensation.
- `failed` -> `PartReservation.Failed`.
- `timeout` -> retried up to 3 total attempts with the same `requestId`/`payloadHash` (short backoff), then best-effort `GET /api/v1/reservations/{requestId}` reconciliation; if still unknown -> `PartReservation.Timeout` (not `Failed`). A subsequent reserve call with the same work order/part retries the same local reservation and `requestId`; `reserved`/`partial`/`failed` reconcile it.
- Network failure (`HttpRequestException`, dropped connection) is treated as an unknown timeout outcome, not `Failed`: it runs the same retry and reconciliation path, because 1C may already have executed the reservation.
- Ambiguous `HTTP 5xx` responses (`500`, `502`, `503`, `504`, and other server errors) are also treated as `timeout`, not `Failed`: 1C may have persisted the reservation before the error response was formed. ServiceFlow retries with the same `requestId`/`payloadHash` and then reconciles with `GET /api/v1/reservations/{requestId}`. `409` remains a conflict failure; other non-2xx responses remain failures.

## Reconciliation — `GET /api/v1/reservations/{id}`

Returns `reservationId`, `requestId`, `status` (`reserved|partial|released|cancelled|not_found`) and `items[{sku, reserved}]`. The mock accepts either `reservationId` or the stable `requestId`. The adapter exposes `ReconcileAsync`; `ReleaseReservationAsync` calls it when 1C answers `status: "releasing"`.

## Release — `POST /api/v1/reservations/{reservationId}/release`

Optional body `{ "requestId": "…", "reason": "manual_release" }`. Response `{ "reservationId": "…", "status": "released" }` (idempotent); `202 { "status": "releasing" }` is followed by reconciliation; `404/not_found` is treated as unknown. Cancellation/late-realization paths send release with a reason.

## Mock

`onec-mock/app.py` keeps stock in memory, is idempotent by `requestId`, enforces `payloadHash` conflicts and `X-ServiceFlow-Token` when `SERVICEFLOW_TOKEN` is set, supports partial reservations, `GET` reconciliation by reservationId/requestId, and idempotent release that restores stock. It is a test double only.

## Not implemented

- Catalog (`GET /api/v1/nomenclature`) and stock (`GET /api/v1/stocks`) sync jobs.
- Event outbox delivery to 1C (`POST /api/v1/events`, G6a).
- Real 1C HTTP service code (BSL).
- Partial issue/consumption documents.
