# S7 / G2 cancellation implementation evidence — r67

Date: 2026-12-17  
Base: `serviceflow-platform-v0.1-r66-2026-12-17.zip`  
Scope: human-initiated cancellation path and persistence metadata; this is a technical evidence note, not a formal milestone-closure decision.

## Changes

1. `WorkOrder.Cancel` now persists the M2/G2 cancellation metadata: `cancel_initiator`, `cancel_reason_code`, `cancel_reason`, `cancelled_by`, `cancelled_at`.
2. The schema maps `cancel_reason` to the prior `cancellation_reason` column via migration `20261217175600_S71WorkOrderCancellationMetadata`; it adds an FK from `cancelled_by` to `users(id)` with `ON DELETE RESTRICT` and a CHECK enforcing all five fields on `Cancelled` and NULL on every other status.
3. The migration fails closed when any historical `Cancelled` WorkOrder exists. It requires an operator to backfill actor/initiator/reason/time from verified audit evidence; it does not invent provenance.
4. `CancelWorkOrderAsync` resolves the immutable ServiceRequest parent id, then locks `ServiceRequest → WorkOrder → PartReservation` in M2 §12.4 order.
5. Cancellation after `started_at` and cancellation of `COMPLETED` orders require the `Manager` role. Dispatcher/Administrator can cancel only before work has started.
6. `SERVICE_CENTER` cancellation returns the linked request to `TRIAGED`; `CUSTOMER` cancellation closes the linked request with the cancellation reason. A `RESOLVED` request is closed when its completed-but-undelivered WorkOrder is cancelled.
7. Pending and failed reservations become `CANCELLED`; active reserved or previously release-failed reservations are moved to release processing. External release remains outside the local transaction and failures remain retryable through the existing reservation-release endpoint.
8. Audit and outbox records include cancellation initiator, reason code, actor and timestamp. WorkOrder DTOs expose the persisted cancellation fields.

## Added or updated tests

- Unit coverage for cancellation metadata validation and customer-driven ServiceRequest closure.
- HTTP/PostgreSQL integration coverage for Dispatcher denial after start, Manager cancellation after start, persisted actor/reason metadata, manager-confirmation audit, and customer-driven closure.
- Migration inventory test updated for the 16th migration and the new metadata columns/check constraint.
- Existing reservation cancellation integration assertion changed so `FAILED → CANCELLED` follows M2 §12.7.2.

## Explicit residuals

- The public HTTP route rejects `initiator=SYSTEM`. A dedicated persisted system identity and trusted system-cancellation entry point are not yet provisioned; this branch must not be simulated with a human user id.
- Cancellation still calls the current `IInventoryClient.ReleaseAsync` adapter after local commit. Durable outbox delivery, 1C inbox reconciliation, timeout/partial reservation states and the live 1C HTTP contract remain under G4/G6a and are not solved by this change.
- Full branch-scoped RBAC remains under G7b and is not claimed complete here.
- The migration is unsafe to apply to a non-empty DB containing old `Cancelled` rows until a reviewed data backfill is prepared. The Down migration drops four metadata fields and is data-lossy.

## Verification status

Static source review and manifest generation were performed in the packaging environment. The environment has no .NET SDK, Docker or PostgreSQL service, so `dotnet build`, xUnit and PostgreSQL migration/integration tests were not run here. The test additions are therefore pending execution in the project's full .NET/PostgreSQL environment. Do not treat user-reported r66 test counts as r67 test results.

## Gate status

This evidence does not close S7 or G2. It implements the staff-executed `SERVICE_CENTER` and `CUSTOMER` branches for reservation states represented by the current model. Trusted `SYSTEM` cancellation and production-grade 1C compensation remain open.
