# ServiceFlow — Roadmap and implementation status

**Current status: v1.0.0 portfolio/demo release (2026-12-21).**

This document replaces the early planning notes (Roadmap rev0.3), which described the state before the S0–S10 implementation. The repository now contains the application code, tests, Docker Compose stack and CI workflow; the table below separates what is actually present from what is planned or explicitly out of scope.

## What is implemented (v1.0.0)

| Area | State | Notes |
| --- | --- | --- |
| Identity, authentication, CSRF, role policies | Implemented | ASP.NET Core Identity with cookie sessions; all write endpoints require authentication and antiforgery validation. |
| Customers, equipment catalog, assets | Implemented | Equipment and customer lifecycle, G3/G5 idempotency rules. |
| Service requests and work orders | Implemented | Status machines, composite create/assign/accept use case, cancellation with reason and initiator. |
| Diagnosis, estimates, repair tasks, work logs | Implemented | Versioned estimates, approvals, appointments with 30-minute buffer and branch checks. |
| Parts and 1C integration | Implemented against the local mock | Contract rev 1: reserve, release, reconciliation, idempotency, payload hash conflicts, timeouts and retries. |
| Audit, notifications, attachments, retention | Implemented | PII masking, 24-month retention policy, local attachment storage. |
| Frontend | Implemented | React 19 + TypeScript + Vite, role-based navigation, PWA manifest/service worker. |
| Analytics | Implemented at baseline level | FastAPI service, outbox worker/consumer, KPI metrics and CSV export; event contract is not validated against external systems. |
| Tests | Present | xUnit unit and integration tests, Vitest API client tests, pytest suites for analytics and the 1C mock, Playwright E2E scenario in `tests/e2e`. |
| CI | Present | GitHub Actions: backend, frontend, Python, Docker builds, Gitleaks, Playwright E2E against Docker Compose. |
| Documentation | Present | README (EN/RU/DE), architecture, API, database, 1C contract, release evidence and decision records. |

Verification evidence is recorded in `docs/release-v1.0.0-evidence-2026-12-18.md`. Local results were obtained on a developer machine; Docker builds, the Playwright E2E scenario and Gitleaks run in GitHub Actions.

## Known limitations (not hidden, not planned for v1.0.0)

- **Real 1C:Enterprise 8.3 is not connected.** `onec-mock/` implements the working contract rev 1; an actual 1C HTTP service, its catalogs, identifiers and authentication still need to be agreed and verified. The mock does not prove production compatibility with a live 1C configuration.
- **Not production-certified.** The release uses disposable local data and local secrets; TLS termination, secret management, backups, observability and a production deployment runbook remain deployment responsibilities.
- **Playwright E2E** requires the Docker Compose stack and a seeded Technician user; it is defined in CI rather than in local evidence.
- **Analytics** worker/consumer and outbox projections are baseline implementations; the business event contract is not yet validated against external systems.
- **Attachments** are stored on the local filesystem; production would use an S3-compatible store.
- **Authentication** uses local Identity accounts only; no external SSO/LDAP, email, SMS or external notification channels.

## Next candidates (not implemented)

1. Connect and verify a real 1C:Enterprise 8.3 HTTP service against contract rev 1 (catalog mapping, identifiers, authentication, rollout checklist).
2. Add operational backup/restore and retention verification for PostgreSQL and attachment storage.
3. Extend analytics beyond baseline: validate the event contract, add forecast experiments only on real accumulated data.
4. Harden deployment: HTTPS behind a trusted reverse proxy, external secret store, observability.
5. Expand E2E coverage for role-restricted scenarios and cancellation flows.

## History

- **M0–M1 (2026-12-10/11):** architecture decisions, solution structure, engineering baseline on `main`.
- **M2–M10 / S2.5–S10 (2026-12-12…2026-12-18):** equipment/customers, service requests, work orders, estimates, scheduling, audit, notifications, attachments, RBAC, PWA, analytics, CI, German public website.
- **v1.0.0 (2026-12-18, re-verified 2026-12-21):** portfolio release published to this repository.
- **2026-12-21:** CI fixes (Python test imports, E2E seed password policy, Gitleaks allowlist for example placeholders and synthetic test keys) and this roadmap.
