# ServiceFlow — Service Center & Equipment Lifecycle Management

A full-stack service-center platform: customers, equipment, service requests, repair work orders, estimates, spare-part reservations through a 1C-compatible API, audit history and operational analytics.

> Status: **v1.0.0** (Portfolio-Release, 2026-12-18; re-verified 2026-12-21). German edition: [README.de.md](README.de.md). Verification: `docs/release-v1.0.0-evidence-2026-12-18.md`. Implementation status and scope: [ROADMAP.md](ROADMAP.md).

## Stack

- **Backend:** C# / .NET 10, ASP.NET Core minimal APIs, EF Core, PostgreSQL 18, ASP.NET Core Identity (cookie + CSRF).
- **Frontend:** React 19 + TypeScript + Vite.
- **Analytics:** Python 3.12 + FastAPI + psycopg.
- **Integration:** 1C-compatible HTTP/JSON mock (FastAPI).
- **Infrastructure:** Docker Compose, PostgreSQL 18, RabbitMQ, nginx.
- **Tests:** xUnit, Vitest (API-client unit tests), pytest. Frontend build is also checked with `tsc --noEmit`.

## Quick start

```bash
cp .env.example .env
# Generate unique secrets for POSTGRES_PASSWORD, ADMIN_PASSWORD,
# ANALYTICS_API_KEY and RABBITMQ_PASSWORD (for example: openssl rand -hex 32).
docker compose up -d postgres rabbitmq
# Apply schema changes explicitly against the disposable local database:
docker compose --profile migrate run --build --rm migrate
# Start the API, UI and background services (the API does not auto-migrate):
docker compose up -d --build
```

Open:

- UI: http://localhost:8088
- API: http://localhost:5080
- OpenAPI skeleton: http://localhost:5080/openapi/v1.json
- Analytics: http://localhost:8081/analytics/v1/dashboard (send `X-Analytics-Key`)
- RabbitMQ management: http://localhost:15672 (credentials from `.env`)
- 1C mock: http://localhost:8082/health

Demo sign-in (isolated local database only):

```text
admin / value configured in ADMIN_PASSWORD
```

The API does not apply EF migrations at startup. Schema changes run only through the explicit `migrate` profile command above. Use that command only for a disposable local database. Before migrating any non-empty database, audit existing data and verify a restorable backup. Migration `20261217180000_S72SystemActor` seeds the dedicated system actor (`system`, NULL password, no roles, no branch). Migration `20261217175600_S71WorkOrderCancellationMetadata` deliberately refuses to run when historical `Cancelled` work orders exist: those rows need a verified initiator, reason code, actor and timestamp backfill first. Its Down migration drops the new cancellation metadata and is data-lossy. This is a dev/demo profile, not a production deployment.

S2.5 demo data (idempotent API script: category, model, customer, equipment): run `python scripts/s25-demo-data.py` with `SERVICEFLOW_URL` (default `http://localhost:5080`), `SERVICEFLOW_USER`, `SERVICEFLOW_PASSWORD`. A second run replays stored G5 responses and creates no duplicates.

## Implemented main flow

1. Sign in as administrator.
2. Create a customer.
3. Create equipment when needed via POST /api/v1/assets (Administrator/Dispatcher role; optional active catalog model; G3 checks and G5 idempotency) or use an already registered, non-archived Asset.
4. Create a service request and triage it.
5. Create a work order from the request, assign an active technician with access to the request branch, and accept the request in one local transaction. Separate request acceptance without an assigned active work order is rejected.
6. Start diagnosis → save the estimate → approve it.
7. Schedule the work order → start work.
8. Reserve a spare part; the API calls the 1C mock.
9. Complete the repair → pass quality control → deliver.
10. Cancel an active work order when necessary: Dispatcher before repair start; Manager after start or for a completed-but-undelivered order. A staff member can record `SERVICE_CENTER` or `CUSTOMER` as the initiator; customer-initiated cancellation closes the linked request, while service-centre cancellation returns it to triage.

The v1.0.0 portfolio release includes the composite create/assign/accept use case, appointment scheduling with 30-minute buffer and technician branch checks, WorkLog, RepairTask, quality/rework, versioned estimates, notifications, attachments, audit retention/PII masking, RBAC, PWA navigation, analytics/CSV, CI and the German public website. The 1C adapter implements the working rev 1 contract against a mock; a real 1C:Enterprise 8.3 configuration is still required for production compatibility.

## Repository layout

```text
src/ServiceFlow.Domain          domain aggregates (Equipment, Operations)
src/ServiceFlow.Application     use cases, contracts, repository interfaces
src/ServiceFlow.Infrastructure  EF Core, Identity, repositories, migrations
src/ServiceFlow.Integration.OneC  1C HTTP adapter
src/ServiceFlow.Api             minimal API endpoints, auth, CSRF, OpenAPI
frontend/                       React + TypeScript + Vite
analytics/                      FastAPI analytics + outbox worker
onec-mock/                      1C-compatible HTTP mock
tests/                          xUnit unit + integration tests
docs/                           architecture, API, database, 1C contract
```

## Local development

```bash
# backend
dotnet tool restore
dotnet build ServiceFlow.sln -c Release
dotnet test ServiceFlow.sln -c Release

# frontend
cd frontend
npm ci
npm run build
npm test
npm run dev

# analytics
python -m pip install -r analytics/requirements.txt
python -m pytest -q analytics
uvicorn app:app --app-dir analytics --reload
```

For local backend runs, set `SERVICEFLOW_CONNECTION`, `Authentication__SeedUserName`, `Authentication__SeedPassword`, `Branches__SeedCode`, `Branches__SeedName`, `Branches__SeedDisplayTimezone`, and optionally `OneC__BaseUrl`, `OneC__Token`, `OneC__TimeoutSeconds`. Without `OneC__BaseUrl` the API uses an in-memory 1C substitute; the token is sent as `X-ServiceFlow-Token` when configured.

## Security notes

- All write endpoints are protected by Identity cookie authentication and antiforgery validation (`X-CSRF-TOKEN`).
- Authorization is enforced server-side with role policies.
- Passwords are hashed by ASP.NET Core Identity.
- Demo credentials and the `.env` file must not be used in production.
- The real 1C endpoint is never called directly from the browser.

## Known limitations

- The 1C adapter is validated against `onec-mock/` (contract rev 1), not against a live 1C:Enterprise 8.3 configuration. The real integration still requires agreeing and verifying catalogs, identifiers, authentication and production rollout.
- The product is a portfolio/demo release, not a production-certified deployment: use disposable local data, unique local secrets and HTTPS behind a trusted reverse proxy.
- Docker builds and the Playwright E2E scenario are defined in `.github/workflows/ci.yml`; they were not executed locally in the build environment. E2E requires the Docker Compose stack and a seeded `Technician` user.
- `analytics/` requires all dependencies from `analytics/requirements.txt` (including `pika` for the RabbitMQ worker/consumer); install with `pip install -r analytics/requirements.txt`.
- The analytics worker/consumer and outbox projections are implemented at baseline level; the business event contract is not yet validated against external systems.
- Authentication uses local ASP.NET Core Identity accounts; no external SSO/LDAP integration, email delivery, SMS or external notification channels.
- Attachment storage is local filesystem; production would use an S3-compatible store and operational backup/retention procedures.

See `docs/architecture.md`, `docs/api.md`, `docs/database.md`, `docs/integration-1c.md` and `README.ru.md`.
