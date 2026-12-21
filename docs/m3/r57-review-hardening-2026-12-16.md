# ServiceFlow r57 — review and hardening report

- **Revision:** r57 (review candidate), 2026-12-16
- **Base:** `serviceflow-platform-v0.1-r56-2026-12-14.zip`
- **Base archive SHA-256:** `15fe0398d91237f2bc6f55f716af6ef94e7047b1e167df05bfe7c9258a9cf0f8`.
- **Purpose:** address independently reviewable concurrency and analytics-access defects found while reviewing r56; correct operator documentation and Compose configuration.
- **Status:** implementation candidate; **not a completed v1.0.0 release** and not formally accepted.

## Canonical G5 document integrity

The six frozen G5 documents were not edited. Their SHA-256 values in this revision are:

| Document | SHA-256 |
|---|---|
| `g5-idempotency-decision-rev12.md` | `fc4c0095906407535293048fa5d1a46104c2fb85ee62c9b5d199ea23e9d2d894` |
| `g5-idempotency-implementation-spec-rev13.md` | `04e49f9d661ba045c6ecd6d9034d87b023d5eca7857c9578042623c3d67c1eb4` |
| `g5-idempotency-er-extension-proposal-rev13.md` | `01ca9725a125ad6534b5c6e8f2a7e2fe8c7e9f61e7bc1bf117d4acf3a9a42816` |
| `g5-idempotency-acceptance-criteria-rev13.md` | `008d00fdaf13a87201e23c28f6de80b5045dcd4e3d32a1ebc3cc8b932a241466` |
| `g5-persisted-users-branches-plan-rev7.md` | `d4cf5311a7de993f8c505d55063600bbe7f821f34bd984a1a782b9febabbb8c9` |
| `s0-decision-register-addendum-g5-rev1.md` | `414740f14842d087c9f096c74d821f07e2c15c5271c857a932a068e99f7339e4` |

## 1. Changes in r57

### 1.1. PostgreSQL concurrency hardening

- Added `LockServiceRequestAsync` and `LockWorkOrderAsync` repository operations. They obtain `SELECT ... FOR UPDATE` row locks and load navigation data only after the lock is held.
- `TransitionRequestAsync` and `TransitionWorkOrderAsync` no longer load mutable entities before opening the transaction. Each transition reads/locks the current row inside the transaction and then applies the domain transition, audit record and outbox event.
- `LockCustomerAsync` and `LockAssetAsync` refresh an already tracked EF entity after the database lock has been granted. This avoids applying a decision using values observed before waiting for a concurrent transaction.
- Work-order creation now serializes on the ServiceRequest row, locks the Asset as well, and rejects a second non-terminal WorkOrder for the same ServiceRequest.
- Added two deterministic PostgreSQL integration tests that use `pg_blocking_pids` to prove a ServiceRequest transition and a WorkOrder transition wait for an existing row lock. These tests are authored but could not be executed in this environment.

**Scope limit:** these fixes serialize individual aggregate transitions; they do not implement the M2 composite process manager. In particular, `CreateWorkOrder → AssignTechnician → AcceptServiceRequest` is still missing. r57 must not be read as evidence that the M2 state-pair invariant is now satisfied.

### 1.2. Analytics access control

- Analytics endpoints now fail closed with HTTP 503 when `ANALYTICS_API_KEY` is not configured.
- Supplied keys are compared with `hmac.compare_digest`; missing or incorrect keys return HTTP 401.
- CORS is deny-by-default. Cross-origin access is allowed only for explicit values in `ANALYTICS_ALLOWED_ORIGINS`; only GET and `X-Analytics-Key` are allowed.
- Added a regression test for the missing-key configuration.

### 1.3. Local Compose and documentation hygiene

- Removed the Compose-level `ALLOW_ASSET_REGISTRATION` override and the API-level `Prototype:EnableAssetRegistration` switch. `POST /api/v1/assets` now always returns `403 gate_r1_not_passed` for an authorized staff role; only a later, separate owner decision and code revision can open it.
- Compose now requires non-empty values for PostgreSQL, RabbitMQ, Administrator and Analytics secrets instead of silently falling back to known default passwords/keys.
- Added an explicit `--migrate-only` process mode and a Compose `migrate` profile. The API container sets `Database__AutoMigrate=false`; regular Production startup also rejects `Database__AutoMigrate=true`. Operators must run the migration profile explicitly for a disposable database and follow the pre-migration audit/backup rule for any non-empty database.
- `.env.example` contains empty secret slots and a reminder to generate unique values; it contains no ready-to-use demo password.
- README files now state that this is a local dev/demo profile, that migrations must not be run against an existing or production database before audit and verified backup, and that equipment registration remains blocked by Gate R1.
- README files no longer claim that the analytics consumer is absent; they accurately describe the worker/consumer path as partial and not yet accepted end-to-end.

## 2. Verification performed in this environment

| Check | Result | Qualification |
|---|---:|---|
| `PYTHONPATH=. python -m pytest -q tests/test_metrics.py` in `analytics/` | 5 passed | Pure metric-function tests. |
| `analytics/tests/test_auth.py` | skipped by pytest | The module has a top-level `pytest.importorskip("psycopg")`; psycopg is not installed in this container. |
| Direct FastAPI auth/CORS smoke with a stubbed psycopg import | passed | Verified health 200, missing key 503, wrong key 401, correct key authorized, and unlisted Origin denied. This is not a substitute for the standard module test with real dependencies. |
| `analytics/tests/test_consumer.py` | not run | Both `pika` and `psycopg` are unavailable; PostgreSQL integration test is also not configured. |
| `PYTHONPATH=. python -m pytest -q tests` in `onec-mock/` | 3 passed | Mock unit/API tests only. |
| `python -m compileall -q analytics onec-mock` | passed | Python syntax compilation only. |
| Parse `docker-compose.yml` with PyYAML | passed | YAML syntax only; Docker Compose was not available for config validation or container startup. |
| .NET Release build / xUnit | not run | .NET SDK is not installed and external network access is unavailable. |
| PostgreSQL concurrency integration tests | not run | No Docker, PostgreSQL server or `SERVICEFLOW_CONNECTION` is available. |
| Frontend TypeScript syntax parse | passed | TypeScript compiler API parsed all 5 `.ts`/`.tsx` source files with 0 parse errors. This does not type-check React/Vite APIs. |
| Frontend dependency install / build | not run | Node.js 22.16.0 and npm 10.9.2 are present, but the npm cache is empty and network DNS is unavailable; `npm ci --offline` fails with `ENOTCACHED` (missing `yallist@3.1.1`). |
| GitHub Actions / remote CI | not run | No remote workflow was dispatched. |

The r56 evidence file reports its author's earlier successful .NET/PostgreSQL runs. Those historical results are not a substitute for executing the new r57 changes. The two new C# concurrency tests are **not independently verified** until they run against PostgreSQL 18.

## 3. Project completion status after source review

The repository is a functioning prototype with meaningful slices already present, but it does not currently meet the Roadmap rev0.4 Definition of Done for v1.0.0.

| Area | Current observed state | Remaining work / gate |
|---|---|---|
| S0 / G5 | S0 planning and G5 closure are recorded in accepted addenda; six accepted G5 documents are immutable. | Preserve the six canonical hashes. |
| S1 | S1.1–S1.7 are formally recorded COMPLETE. | Remote CI evidence remains separate. |
| S2.1–S2.4 | Persistence and several Customer/Equipment commands exist; r56 contains S2.4 evidence. | S2.5 is not complete. Gate R1 still blocks asset registration; CAT-03, G7b and other documented limits remain. S2.1 formal acceptance and required data-audit-before-migration conditions must not be inferred from tests alone. |
| S3 — ServiceRequests | Basic create/list and several status endpoints exist. | G14 number format is still open; full lifecycle, permissions, state-pair checks and end-to-end customer access are incomplete. |
| S4 — WorkOrders | Basic WorkOrder, diagnosis text/costs, estimate decision and quality/delivery actions exist. | M2 composite orchestration is missing; no proper AssignTechnician flow or active-technician/branch validation; estimates are not the full versioned Estimate/EstimateItem model; G1, G9 and G14 remain relevant. Current standalone transitions can produce status pairs that M2 does not permit. |
| S5 — Scheduling / WorkLog / RepairTask | A basic `ScheduleWorkOrder` action exists. | No `Appointment`, `WorkLog` or `RepairTask` aggregate/model was found in the C# source; G8, G15 RepairTask status model and G16 remain open. |
| S6 — Parts / 1C | Parts and reservations exist; an HTTP adapter and a 1C-compatible mock exist; outbox worker and RabbitMQ consumer code exist. | No live 1C configuration/contract was supplied or tested; G4, G2 and G6a are not closed end-to-end. Cancellation/timeout compensation and warehouse quantity semantics require further work. |
| S7 — repair completion | Basic completion, quality pass/fail, delivery and cancellation actions exist. | Full reason/actor-driven cancel choreography, parts compensation and reopen lifecycle are incomplete; G2 still blocks the complete saga. |
| S8 — security / audit / notifications | Cookie auth, CSRF, basic roles and audit/outbox records exist. | Full G7b RBAC/branch/customer access, attachments (G10), retention/audit policy (G11), privacy/removal policy (G13), notifications and hardening are not complete. |
| S9 — Frontend / PWA | One React operations console with tabs exists. | No role-specific UI for all six roles, no PWA/service worker, no frontend test files, and important flows still use demo/static values (including a generated technician UUID rather than an actual selected user). |
| S10 — Analytics / release | FastAPI analytics, outbox worker, consumer, Compose and a CI workflow file exist. | G6b and G12b remain; analytics reads operational tables directly, SLA is a fixed 72-hour calculation, event envelope/projection is not accepted end-to-end, and no production deployment/release validation exists. |
| P0–P4 — public site/demo | No public-site implementation was found in the current source tree. | Entire parallel public-site/demo direction remains outstanding. |

## 4. Critical defects still open

1. **M2 composite lifecycle (P1):** a WorkOrder must be created, assigned to a real branch-eligible Technician and accepted with its ServiceRequest atomically. The existing endpoint does not implement that process manager; the new row locks do not solve the cross-aggregate invariant.
2. **Technician identity (P1):** the frontend currently supplies `crypto.randomUUID()` as `technicianId`. That does not identify a real Technician and the backend does not verify that the user exists, is active, has the Technician role or is available in the target branch.
3. **G14 / number allocation (P1/P2):** current random-looking request/order numbers are implementation details, not an accepted numbering policy with guaranteed user-facing search semantics.
4. **Reservation/cancellation race (P1):** `ReservePartAsync` reads WorkOrder before its first transaction, calls the external inventory service, then finalizes the reservation/cost in a later transaction without locking/rechecking the WorkOrder. `CancelWorkOrderAsync` does not orchestrate compensation of pending/reserved parts. `ReleaseReservationAsync` also loads a reservation before its transactions and updates it without a row lock. G2 saga semantics and cancellation compensation remain incomplete.
5. **1C production integration (P1):** the current mock cannot prove the actual 1C contract, response codes, stock units, warehouse mapping, idempotency and compensation semantics.
6. **RBAC / data privacy / retention (P1):** the existing role checks are not the complete G7b matrix and do not prove multi-branch/customer membership, consent, deletion/retention or data-access requirements.
7. **Release controls (P1):** no .NET, PostgreSQL, frontend or full Docker/CI run was possible for r57. No migration or deployment should be made against real data based on this review-only environment.

## 5. Safety and formal status

- No database, production environment, Git remote, pull request, push, merge or CI workflow was changed by this revision.
- No EF migration was added or applied.
- Gate R1 remains closed; `POST /api/v1/assets` remains protected by its application-level guard.
- Contact POST remains restricted to the existing test-only condition; `CustomerContactAdded` is not introduced.
- G7b is not accepted; CAT-03 remains out of scope; the six accepted G5 documents are not edited.
- The r57 changes do not formally accept S2.1–S2.5 or open/complete S3–S10.

## 6. Release decision

**Do not label r57 as complete, production-ready or v1.0.0.** It is a hardening candidate with independently run Python tests and unexecuted .NET/PostgreSQL changes. Before accepting it, run the Release build and the full Unit/Integration suites on .NET 10 + PostgreSQL 18, specifically execute the two new row-lock tests, then address the open M2/G14/G1/G2/G4/G6a/G6b/G7b/G8/G9/G10/G11/G12b/G13/G16 dependencies and finish S2.5–S10 plus P0–P4.
