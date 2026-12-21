# Decision-register implementation addendum — G2 / S7, r67

Date: 2026-12-17  
Base revision: r66  

This addendum records implementation evidence only. It does not silently replace any owner decision, formally close G2/S7, or alter the frozen G5 documents.

## Implemented in r67 candidate

- Persisted cancellation initiator, reason code, free-text reason, actor and timestamp.
- Enforced M2 §12.4 lock order for WorkOrder cancellation.
- Enforced Manager authorization for cancellation after `started_at` and for `COMPLETED` orders.
- Split `SERVICE_CENTER` cancellation (ServiceRequest returns to `TRIAGED`) from `CUSTOMER` cancellation (ServiceRequest closes).
- Converted `FAILED` reservations to `CANCELLED` during WorkOrder cancellation and kept active releases retryable.
- Added CHECK/FK constraints and a fail-closed migration preflight for legacy cancelled rows.

## Not implemented / still gated

- `SYSTEM` cancellation: no dedicated persisted system actor and no trusted worker command have been provisioned. The public route rejects this initiator.
- Durable outbox/inbox coordination and the real 1C contract remain under G4/G6a. The current external release remains an adapter call after the local transaction.
- G7b branch-scoped authorization remains open.

## Data migration guard

Migration `20261217175600_S71WorkOrderCancellationMetadata` aborts if historical rows with `status='Cancelled'` exist. Before applying it to any non-disposable database, inspect `work_orders` and the audit history, prepare a verified backfill, and verify a restorable backup. The migration Down removes cancellation provenance and must not be used without a backup and explicit rollback decision.

## Formal status

G2/S7 remains technically partial and is not marked closed by this addendum. The owner must review the evidence and the remaining system/integration boundaries before any formal milestone acceptance.
