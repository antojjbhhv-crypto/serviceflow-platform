# ServiceFlow r86 — S8.5/S8.6: attachments (G10), audit retention (G11), PII protection (G13)

- Revision: r86 (review candidate), 2026-12-18
- Base: r85 (`A:\\serviceflow-platform-v0.1-r85-2026-12-18.zip`)
- Status: candidate for review; **not v1.0.0**. Migrations: 28 (27 `S85Attachments`, 28 `S86RetentionPii`).

## 1. Implemented

### S8.5 attachments (G10)
- `Attachment` domain entity, EF configuration (`attachments`, 4 CHECK constraints, entity index, unique storage key, FK `uploaded_by` → `users`), migration 27.
- `IAttachmentStore` / `LocalAttachmentStore` (`Attachments:StoragePath`, atomic temp-file write, strict storage-key validation, path root containment).
- `AttachmentService` and routes `GET/POST /api/v1/attachments`, `GET/DELETE /api/v1/attachments/{id}`, `GET /api/v1/attachments/{id}/content`.
- Validation: PDF/PNG/JPEG by content type and magic bytes, 10 MB cap, safe file name, bounded streaming read; `AttachmentException` mapped to 400/413/415.
- Access: staff branch scope + Customer membership check; read roles include all staff + Customer, write roles Administrator/Dispatcher/Technician/Customer.
- Audit: `attachment.uploaded` / `attachment.deleted`; delete removes metadata and file.
- `G5BodyCaptureMiddleware` skips `/api/v1/attachments` so uploads above 1 MiB work; `docker-compose.yml` adds `serviceflow-attachments` volume and `Attachments__StoragePath`; `appsettings.json` sets default storage path.

### S8.6 retention (G11)
- Migration 28 adds `purge_expired_audit_logs()` (`SECURITY DEFINER`, 24-months cutoff, disables/re-enables `trg_audit_logs_append_only` inside the call, revoke from PUBLIC).
- `IOperationsRepository.PurgeExpiredAuditLogsAsync`, `OperationsService.PurgeExpiredAuditLogsAsync`, hosted `AuditRetentionService`, route `POST /api/v1/audit/retention/purge` (Administrator).
- Append-only trigger still rejects direct UPDATE/DELETE with SQLSTATE 55000.

### S8.6 PII (G13)
- `Customer.Anonymize`, `CustomerContact.Anonymize`; migration 28 adds `customers.anonymized_at`/`anonymized_by` (+ index, FK).
- `POST /api/v1/customers/{id}/anonymize` (Administrator, reason body): only archived customers; clears customer PII and `archive_reason`, anonymizes and deactivates contacts, writes `customer.anonymized`; never deletes `audit_logs`.
- `PiiMasker`/`PiiPolicy`: customer/contact PII responses masked for roles other than Administrator/Dispatcher; exception logs masked via `PiiMasker.MaskText`.
- OpenAPI updated to 93 paths / 112 operations (7 new operations).

## 2. Verification (r86)

| Check | Result |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 warnings / 0 errors |
| Unit (`ServiceFlow.UnitTests`) | **83/83 passed** (+5 `PiiMaskerTests`) |
| Integration with `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **302/302 passed** (r85: 298; +4 `S85S86IntegrationTests`) |
| Integration without `SERVICEFLOW_CONNECTION` | 89 passed, 213 skipped, 0 failed |
| Migrations | 28 applied and rolled back in `PostgreSqlMigrationTests` |
| OpenAPI contract (`ApiContractTests`) | passed (93 paths / 112 operations) |

New tests (`tests/ServiceFlow.IntegrationTests/Operations/S85S86IntegrationTests.cs`):
- attachment upload/list/download/delete + audit + >1 MiB body;
- attachment validation (type, size, file name), membership/branch/role access;
- audit retention purge (24-month cutoff, audit entry, trigger stays append-only);
- customer anonymization (archived precondition, PII cleared, contacts anonymized, audit rows preserved, 409 on repeat, response/log masking).

## 3. Invariants

- Six G5 documents unchanged; no production data rollback; no destructive schema action.
- G10, G11, G13 closed by code; formal acceptance of r86 is separate.
- Open gates remaining: G8 (S5.4), S6/S7.3 integration, S10 analytics/Docker/CI/E2E, S9 frontend/PWA, P0–P4 (German language per owner 2026-12-18), Release v1.0.0.
