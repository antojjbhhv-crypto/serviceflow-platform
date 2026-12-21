# ER addendum rev 5.2.6 — customer anonymization (G13)

- Date: 2026-12-18
- Basis: owner decision G13 (2026-12-18): "обезличивание клиента по запросу без удаления audit_logs".
- Scope: adds two nullable columns to `customers` (migration 28 `S86RetentionPii`):
  - `anonymized_at timestamptz NULL`
  - `anonymized_by uuid NULL REFERENCES users(id) ON DELETE RESTRICT`
- Constraint: anonymization is allowed only for archived customers; `audit_logs` remains append-only and is not deleted.
- No other ER changes; `attachments` was already defined in the ER model.
