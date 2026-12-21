# ServiceFlow r59 — hardening review and corrective patch

- **Revision:** r59 (review candidate), 2026-12-17
- **Base:** `serviceflow-platform-v0.1-r58-2026-12-16.zip`
- **Scope:** close verified retryability/UI/documentation defects found during independent static review of r58; no database schema change.
- **Formal status:** this document does not mark any roadmap stage or deferred gate COMPLETE. The r58 formal decision records and six accepted G5 documents remain unchanged.

## 1. Defect: late external reservation release was not retryable

### r58 behaviour

When a work order was cancelled while `ReserveAsync` was in flight, r58 correctly kept the local `PartReservation` in terminal `Cancelled` status and attempted to release a late external reservation. However, the late external reservation ID was not stored on the row. If `IInventoryClient.ReleaseAsync` failed, r58 wrote only `part.reservation.late_release_failed` to `audit_logs`. The existing `POST /api/v1/reservations/{id}/release` treated every `Cancelled` reservation as a no-op, so the compensation could not be retried after failure or process restart.

### r59 correction

- When a late confirmation is received for a `Cancelled` row, `RecordLateExternalReservation` persists the external reservation ID in the existing `external_reservation_id` column before attempting release.
- `Cancelled` remains terminal; no `ReservationStatus` transition or schema migration was introduced.
- Successful compensation clears the persisted external ID only after the release call and local completion transaction succeed.
- Failed compensation leaves the external ID on the `Cancelled` row. The existing release endpoint recognizes this state and retries the release; failure is audited and the local status remains `Cancelled`.
- Added a domain unit test for persistence/clearing semantics and a PostgreSQL integration test for `release failure -> retry success`, including checks that `Cancelled` remains terminal.

The 1C side must still honour idempotent release semantics. That production guarantee cannot be established against the mock; it remains part of G4 and requires the real 1C contract.

## 2. Defect: frontend exposed a Gate R1-blocked action

The backend correctly returned `403 gate_r1_not_passed` for `POST /api/v1/assets`, but the Equipment screen still showed an enabled create form. r59 removes that form and displays an explicit Gate R1 notice. Existing assets remain visible and selectable for service requests. No alternative registration route or bypass was added.

The Reservations table exposes `Release / retry` only for `Reserved`, `PendingRelease`, `ReleaseFailed`, and `Cancelled` rows that still contain an external reservation ID. This gives staff a visible way to run the existing retry command for a persisted late compensation.

## 3. Frontend test discovery

The r58 frontend configured `vitest run` but contained no test files, so `npm test` exited with “No test files found”. r59 adds three Node-environment tests for the API client:

1. GET headers and cookie credentials;
2. CSRF/idempotency headers and reuse of the idempotency key after a retryable failure;
3. handling of a successful 204 response.

The tests are included in `frontend/src`, which is already covered by `tsconfig.json`. They have not been executed in this review environment because dependency installation (`npm ci`) did not complete before timeout. The owner previously reported `npm ci` and `npm run build` passing for r58; that result is recorded as owner-reported, not independently reproduced here.

## 4. Documentation correction

`README.md` and `README.ru.md` previously described M2 composite orchestration as not implemented. They now state the implemented scope accurately: create work order + assign active technician + accept request is atomic; late reservation compensation is retryable; complete M2, the scheduling/WorkLog/RepairTask lifecycle, all deferred gates, complete RBAC, production 1C, PWA and release work remain outstanding.

## 5. Checks performed for r59

| Check | Result | Qualification |
|---|---:|---|
| `analytics/tests/test_metrics.py` | 5 passed | Run in `analytics/` |
| `onec-mock/tests` | 3 passed | Run in `onec-mock/` |
| TypeScript syntax transpilation | 5 source files, 0 syntax diagnostics | Syntax-only check using globally available TypeScript; not a full typecheck or Vite build |
| API client runtime smoke | 1 scenario passed | Executed transpiled `api.ts` under Node; verified CSRF header, cookie credentials, and idempotency-key reuse after HTTP 503 |
| `npm ci` | Timed out | Dependency installation did not complete here |
| `npm run build` / `npm test` | Not run | Owner's r58 build result is separate; new Vitest tests need execution in a dependency-enabled environment |
| .NET build / unit / PostgreSQL integration | Not run | .NET SDK, Docker and PostgreSQL are not installed in this environment; the two new C# tests are therefore unverified here |

The r58 author-reported results remain: .NET 10 build 0 warnings/0 errors, Unit 37/37, Integration 242/242 on PostgreSQL 18.1; Python metrics 5/5 and mock 3/3. They are not represented as r59 test results.

## 6. Preserved boundaries

- No EF migration or database schema change.
- The six accepted G5 documents remain byte-for-byte unchanged.
- `POST /api/v1/assets` remains blocked by Gate R1.
- Customer contact POST remains test-only; no `CustomerContactAdded` event was added.
- G7b is not accepted; CAT-03 remains outside v1.
- No Git commit/push/PR, remote CI, external 1C call, production migration or deployment was performed.

## 7. Remaining decisions and dependencies

The repository's own S0 decision register still records deferred items beyond the live 1C dependency: G14 business-number format; G7b full RBAC; G8 scheduling constraints; G9 estimate/tax/currency rules; G10 attachment rules; G11 retention/backup evidence; G12b hosting; G13 personal-data lifecycle; G15 details for S2/S5; and the G4 live 1C contract. Some of these can be advanced with documented owner-approved defaults, but they must not be silently treated as accepted decisions. Gate R1 remains closed unless separately opened by a specific owner decision.

**Conclusion:** r59 closes the newly confirmed retryability defect in the late-reservation compensation path, removes a misleading UI action blocked by Gate R1, and adds a first frontend test suite. r59 remains a review candidate, not an accepted production release. The .NET tests and new Vitest suite must be run in their supported environments before technical acceptance.
