# G14 — Business number format for `ServiceRequest.number` and `WorkOrder.number` (owner-approved default)

- **Status:** Accepted for S3/S4 implementation by owner instruction 2026-12-17 («продолжаем дальше, пока не закончим проект и не будет готов v1»), as a documented default where the S0 register left the format open.
- **Date:** 2026-12-17
- **Scope:** format, uniqueness, prefix/year, allocation in concurrency, and reopen behaviour for the two business numbers. No schema change is required: both columns already exist, are `text` and carry a `UNIQUE` index from the baseline migrations.

## 1. Format

| Entity | Pattern | Example | Length |
| --- | --- | --- | --- |
| `ServiceRequest.number` | `SR-{YYYY}-{seq:000000}` | `SR-2026-000001` | 15 |
| `WorkOrder.number` | `WO-{YYYY}-{seq:000000}` | `WO-2026-000001` | 15 |

- `YYYY` — year in UTC at the moment the number is allocated.
- `seq` — six-digit zero-padded sequence, starting at `000001`, per entity kind **per year**, global (not per branch).
- Prefix is fixed in upper case; the number is stored exactly as produced.
- The format is produced only by the allocator (`AllocateBusinessNumberAsync`); the baseline `UNIQUE (number)` constraints remain the database-level duplicate guard. A regex `CHECK` on existing `number` columns is not added: legacy direct-SQL fixtures and existing rows may carry other values, and the format is an application policy, not a data-integrity condition for historical rows.

## 2. Uniqueness and allocation in concurrency

- Uniqueness is global per column: `UNIQUE (number)` — unchanged from the baseline (ER §4.1).
- Allocation happens inside the same transaction as the business insert, via the PostgreSQL sequence table `business_number_sequences` (`entity_kind`, `year` primary key, `last_value`) using `INSERT … ON CONFLICT (entity_kind, year) DO UPDATE SET last_value = business_number_sequences.last_value + 1 RETURNING last_value` — one atomic statement; concurrent transactions block on the row and receive distinct values.
- A rolled-back transaction keeps the consumed value (gap-tolerant, like any sequence) — gaps are acceptable and never produce duplicates.
- `seq` is not reused and not reset inside a year. Year boundary is UTC (`2026-12-31T23:59:59Z` → `SR-2026-…`, `2027-01-01T00:00:00Z` → `SR-2027-000001`).
- No separate per-year reset job: the sequence row is keyed by year, so a new year naturally starts at `000001`.

## 3. Reopen

- `ReopenServiceRequest` (ER §6.1 `CLOSED → TRIAGED`) keeps the existing `ServiceRequest.number` — a business number is never re-issued or changed for an existing request.
- A new WorkOrder created for the reopened request receives the next `WO-{YYYY}-{seq:000000}` value.

## 4. Migration and audit

- Migration `S31BusinessNumberSequences` adds only the `business_number_sequences` table with `entity_kind IN ('SR', 'WO')`, year and non-negative value checks; existing rows in `service_requests`/`work_orders` are not modified.
- Audit: number allocation is part of the same transaction as `asset.created` / `request.created` / `workorder.created`; no separate audit event is emitted for the sequence increment.
- Outbox/events keep carrying the allocated `number` (`ServiceRequestCreated`, `WorkOrderCreated`).

## 5. Explicit non-goals

- Human-entered or branch-specific numbering, and any format requiring a separate numbering authority outside ServiceFlow, remain out of scope.
- G14 does not change `WorkOrder.reject_reason`, `cancel_reason_code`, `cancel_initiator` — those are G2/S7 work.
