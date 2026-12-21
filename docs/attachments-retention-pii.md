# ServiceFlow — Attachments, Audit Retention and PII Protection

Revision: r86 (2026-12-18). Implements owner decisions G10, G11 and G13.

## Attachments (G10)

- Allowed types: PDF (`application/pdf`), PNG (`image/png`), JPEG (`image/jpeg`), detected by magic bytes and matching declared content type.
- Maximum size: 10 MiB (`10 485 760` bytes).
- Storage: local directory from `Attachments:StoragePath`; files are stored under server-generated keys `[0-9a-f]{32}.{pdf|png|jpg}`; user file names are validated and never used as paths.
- Routes (all under `/api/v1`):
  - `GET /attachments?entityType=&entityId=` — list metadata for a `ServiceRequest`, `WorkOrder` or `Diagnostic`;
  - `POST /attachments` — multipart form (`entityType`, `entityId`, `file`);
  - `GET /attachments/{id}` — metadata;
  - `GET /attachments/{id}/content` — content download (`X-Content-Type-Options: nosniff`);
  - `DELETE /attachments/{id}` — delete metadata and stored file.
- Roles: upload/delete — Administrator, Dispatcher, Technician, Customer; read — all staff roles and Customer.
- Access: staff are limited by branch scope; Customer-only users require `customer_user_accounts` membership of the owning customer.
- Audit: `attachment.uploaded` and `attachment.deleted` rows include entity reference, file name, content type and size in `details`.
- Errors: unsupported type → 415 `unsupported_media_type`; oversize → 413 `payload_too_large`; invalid input → 400 `validation_error`.

## Audit retention (G11)

- `audit_logs` are retained for 24 months.
- SQL function `purge_expired_audit_logs()` (migration 28, `SECURITY DEFINER`) disables `trg_audit_logs_append_only` for the duration of one transaction, deletes rows with `created_at < clock_timestamp() - interval '24 months'`, re-enables the trigger and returns the deleted count. `EXECUTE` from `PUBLIC` is revoked.
- The append-only trigger continues to reject direct `UPDATE` and `DELETE` (SQLSTATE 55000) outside the procedure.
- `AuditRetentionService` (hosted service) runs the procedure on startup and every 24 hours; `POST /api/v1/audit/retention/purge` (Administrator) triggers it manually. A purge of at least one row writes `audit.retention_purged`.

## PII protection (G13)

- Masking rules (`PiiMasker`):
  - email → first local character + `***@domain`;
  - phone → `***` + last four digits;
  - person name → first character + `***`;
  - address → `***` for non-empty values.
- Responses: `CustomerDto` and `ContactDto` PII fields are returned unmasked only to Administrator and Dispatcher; other staff receive masked values. Customer access remains restricted by membership checks.
- Logs: `ExceptionHandlingMiddleware` logs exception details through `PiiMasker.MaskText` (email/phone patterns masked).
- Customer anonymization: `POST /api/v1/customers/{id}/anonymize` (Administrator, body `{ "reason": "..." }`) requires an archived customer and is irreversible: `customers` PII fields are replaced (`name` → `Anonymized customer <id>`, contact fields cleared, `anonymized_at`/`anonymized_by` set), all `customer_contacts` of the customer are anonymized and deactivated, and `archive_reason` is cleared. `audit_logs` are never deleted or updated; `customer.anonymized` is appended with the reason.
- Schema: migration 28 adds `customers.anonymized_at` and `customers.anonymized_by` (FK to `users`, Restrict); migration 27 adds `attachments` (ER table already defined).
