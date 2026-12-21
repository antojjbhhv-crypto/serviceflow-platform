# Database

PostgreSQL 18. Migrations are in `src/ServiceFlow.Infrastructure/Persistence/Migrations`. In the supplied Compose profile, the API does not migrate at startup (`Database__AutoMigrate=false`). Apply schema changes explicitly with `docker compose --profile migrate run --build --rm migrate`, which runs `ServiceFlow.Api.dll --migrate-only` and exits before Identity seeding or HTTP startup. Automatic migration via `Database__AutoMigrate=true` is allowed only outside Production; Production startup rejects this setting. Before applying migrations to a non-empty database, complete the documented data audit and verify a restorable backup.

## Operational tables

| Table | Purpose |
|---|---|
| `branches` | Service-center branches |
| `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens` | ASP.NET Core Identity persistence |
| `user_branch_access` | Staff access to a branch (`access_scope` reserved for G7b) |
| `customers` | Customer card; `branch_id` is the home branch |
| `assets` | Equipment units owned by a customer; unique serial number |
| `service_requests` | Requests with priority, lifecycle status, `customer_contact_id` (nullable), `closed_reason`, `reopened_reason` |
| `work_orders` | Repair orders, diagnosis, costs, warranty; `rework_reason` (S7.1, migration `20261217185000_S71ReworkReason`, CHECK `status <> 'Rework' OR btrim(rework_reason) <> ''`) |
| `estimates`, `estimate_items` | Versioned estimates and line items (migration `20261217151911_S41EstimatePersistence`); G9: `currency` allowlist (default EUR), `tax_rate`/`tax_amount`/`total_with_tax` consistency checked in DB (migration `20261217183500_S45EstimateTerms`) |
| `diagnostics` | Diagnostic protocols, one final per work order (migration `20261217154131_S42DiagnosticPersistence`) |
| `appointments` | Technician schedule; exclusion constraint prevents overlapping active appointments (migration `20261217160955_S51AppointmentPersistence`) |
| `notifications` | In-system notifications per user; display of events, not a source of truth (migration `20261217162317_S81Notifications`) |
| `work_logs` | Work time records; open record has NULL `ended_at`/`minutes`, closed computes minutes from the interval (migration `20261217163513_S52WorkLogPersistence`) |
| `repair_tasks` | Repair tasks (child of a work order) with G15 statuses `PLANNED`/`IN_PROGRESS`/`COMPLETED`/`CANCELLED`; optional `client_key` + `request_fingerprint` with UNIQUE `(work_order_id, client_key) WHERE client_key IS NOT NULL` for the RepairTask-Key header (migration `20261217164000_S53RepairTaskPersistence`) |
| `business_number_sequences` | Per-kind, per-year atomic counters for `ServiceRequest.number` / `WorkOrder.number` (G14) |
| `parts` | Spare-part catalog (snapshot of the 1C nomenclature contract) |
| `part_reservations` | Reservation attempt and 1C reservation id |
| `audit_logs` | Append-only action history: `request_id` (varchar 128) is filled from the request trace id; trigger `trg_audit_logs_append_only` rejects UPDATE/DELETE (migration `20261218032420_S82AuditHardening`) |
| `outbox_events` | Transactional outbox, drained by `analytics-worker` |
| `client_idempotency_records` | G5 idempotency records for create commands |
| `equipment_categories`, `equipment_models` | Equipment catalog |

## Conventions

- UUID primary keys.
- `timestamp with time zone` is stored in UTC.
- Enum values are stored as text for readability and migration safety.
- Money is `numeric(12,2)`; the domain rounds to two decimals.
- FKs use `RESTRICT`; operational history is not cascaded away.
- `assets.serial_number`, `service_requests.number`, `work_orders.number`, `parts.sku` are unique.
- Indexes cover request/work-order status, audit creation time and outbox publication.

## Ownership

ServiceFlow owns customers, assets, requests, work orders, diagnostics, estimates and audit history. 1C is the source of truth for nomenclature, prices, stock and physical warehouse documents; `parts` and `part_reservations` in ServiceFlow are a synchronized snapshot and demand record, not an independent stock ledger.

## System actor (migration 20261217180000_S72SystemActor)

Migration `20261217180000_S72SystemActor` inserts the dedicated system actor `users.id = 00000000-0000-0000-0000-000000000001` (`user_name = 'system'`, no branch, NULL password hash, no roles, status `ACTIVE`). It cannot authenticate through Identity and is referenced as `work_orders.cancelled_by` by trusted SYSTEM cancellations. `Down` deletes the row only when no work order references it.

## S7 cancellation metadata (migration 20261217175600)

`work_orders` persists `cancel_initiator`, `cancel_reason_code`, `cancel_reason`, `cancelled_by` and `cancelled_at`. `cancelled_by` references `users(id)` with `ON DELETE RESTRICT`. A CHECK constraint requires all five fields for `status = 'Cancelled'` and requires all five to be NULL for every other status. The former `cancellation_reason` column is renamed to `cancel_reason`.

The migration aborts before changing the schema when any historical `Cancelled` row is present. It does not fabricate an initiator or actor; operators must backfill from verified audit evidence after a database backup. The Down migration removes the four metadata columns and therefore discards initiator/reason-code/actor/time information. Do not use Down on a database with cancellation history unless a restorable backup is available.

## Estimates (migration 20261217151911_S41EstimatePersistence)

`estimates` stores one row per `(work_order_id, version)` (`ux_estimates_work_order_version`) with `status` in `Draft`, `PendingApproval`, `Approved`, `Rejected`. A partial unique index `ux_estimates_approved_per_work_order` (`work_order_id WHERE status = 'Approved'`) allows at most one approved version per work order. `currency` is `char(3)` with a `^[A-Z]{3}$` format CHECK; money columns are `numeric(18,2)` and the total CHECK requires `total = labor_total + parts_total + extra_total` and non-negative values. `approved_by` references `users(id)` (`RESTRICT`); CHECK constraints require `approved_by`/`approved_at` only for `Approved` and a non-empty `rejection_reason` only for `Rejected`.

`estimate_items` stores `kind` in `Labor`, `Part`, `Extra`, `quantity numeric(18,4) > 0`, `unit_price numeric(18,2) >= 0`, `line_total numeric(18,2) >= 0` (rounded half-up from `quantity * unit_price`), a nullable `part_id` that is required for `Part` items and must be NULL otherwise, and `estimate_id` referencing `estimates(id)` (`RESTRICT`). Both tables are dropped by `Down`. G9 (D-09: taxes, `valid_until`, currency list) remains open.

## Diagnostic protocols (migration 20261217154131_S42DiagnosticPersistence)

`diagnostics` stores `work_order_id` and `author_id` (both `RESTRICT` foreign keys to `work_orders` and `users`), `fault_category`, `conclusion`, `complexity` (text, non-null), nullable `estimated_hours numeric(10,2)` and `is_final boolean`. CHECK `ck_diagnostics_final_content` requires non-empty `fault_category` and `conclusion` when `is_final = true`; `ck_diagnostics_estimated_hours_non_negative` forbids negative hours. The partial unique index `ux_diagnostics_final_per_work_order` on `(work_order_id) WHERE is_final = true` enforces at most one final protocol per work order. Final protocols are read-only in the domain. `Down` drops the table.

## Transaction retry (M2 §12.4)

`EfTransactionRunner` repeats the whole use case in a fresh `READ COMMITTED` transaction (freshly loaded aggregates, up to 3 attempts) on PostgreSQL `40001`/`40P01` or EF `DbUpdateConcurrencyException`; any other failure rolls back and propagates. Tests: `EfTransactionRunnerRetryTests`.

## Appointments (migration 20261217160955_S51AppointmentPersistence)

Migration creates the `btree_gist` extension and the `appointments` table: `work_order_id` and `technician_id` (`RESTRICT` foreign keys to `work_orders` and `users`), `starts_at`, `ends_at` (`timestamptz`), `status` (`Planned`, `Confirmed`, `Cancelled`), `note`. CHECK `ck_appointments_interval` requires `ends_at > starts_at` (XA-07); CHECK `ck_appointments_status` limits the status values. The exclusion constraint `ex_appointments_technician_active` (`EXCLUDE USING gist (technician_id WITH =, tstzrange(starts_at, ends_at, '[)') WITH &&) WHERE status IN ('Planned','Confirmed')`) enforces XA-08 at the database level (SQLSTATE `23P01`, surfaced as `409`). `Down` drops the table; the `btree_gist` extension remains installed.

## Notifications (migration 20261217162317_S81Notifications)

`notifications` follows the ER shape: `user_id` (`RESTRICT` FK to `users`), `type` (100), `title` (200), `body` (1000), `entity_type` (100), `entity_id`, nullable `read_at`, `created_at`. Indexes: `ix_notifications_user_id_created_at` and `ix_notifications_entity`. Rows are written in the same transaction as the business command; `Down` drops the table.

## Work logs (migration 20261217163513_S52WorkLogPersistence, G16)

`work_logs` stores `work_order_id → work_orders(id)` and `technician_id → users(id)` (both `RESTRICT`), `started_at NOT NULL`, nullable `ended_at` and `minutes`, `comment` (text). CHECK `ck_work_logs_state` requires `(ended_at IS NULL AND minutes IS NULL) OR (ended_at >= started_at AND minutes = floor(extract(epoch FROM (ended_at - started_at)) / 60))`; `ck_work_logs_minutes_non_negative` requires `minutes IS NULL OR minutes >= 0`. Open records are created by `StartWorkLog` (started_at = UTC now, ended_at/minutes NULL); `StopWorkLog` sets ended_at = UTC now and calculated minutes. Indexes: `ix_work_logs_work_order_id`, `ix_work_logs_technician_id`. `Down` drops the table. A narrow ER baseline amendment is recorded in `docs/er-diagram.md` §4.4.1 and `docs/m3/decisions/g16-worklog-er-addendum-rev1.md`.
