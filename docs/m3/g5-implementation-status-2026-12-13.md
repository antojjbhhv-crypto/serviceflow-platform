# ServiceFlow — G5 implementation status (2026-12-13)

- **Status:** Work in progress; G5 is not closed
- **Source:** owner-provided `serviceflow-platform-working-tree-2026-12-13.zip`
- **Scope:** persisted Identity/branches prerequisite and ordered EF migration preparation
- **Git:** no `.git` directory in supplied archive; no commit, push, merge, PR, or remote ref operation performed

## 1. Accepted baseline and documents

The five accepted G5 documents remain byte-identical to their accepted SHA256 values:

| Document | SHA256 |
|---|---|
| `g5-idempotency-decision-rev12.md` | `FC4C0095906407535293048FA5D1A46104C2FB85EE62C9B5D199EA23E9D2D894` |
| `g5-idempotency-implementation-spec-rev13.md` | `04E49F9D661BA045C6ECD6D9034D87B023D5ECA7857C9578042623C3D67C1EB4` |
| `g5-idempotency-er-extension-proposal-rev13.md` | `01CA9725A125AD6534B5C6E8F2A7E2FE8C7E9F61E7BC1BF117D4ACF3A9A42816` |
| `g5-idempotency-acceptance-criteria-rev13.md` | `008D00FDAF13A87201E23C28F6DE80B5045DCD4E3D32A1EBC3CC8B932A241466` |
| `g5-persisted-users-branches-plan-rev7.md` | `D4CF5311A7DE993F8C505D55063600BBE7F821F34BD984A1A782B9FEBABBB8C9` |

Base S0 r2 remains unchanged. Separate accepted addenda record G5 acceptance and the Identity claim-key correction. ER is locally amended to rev5.2.1 only for the standard Identity claim surrogate key types; G5 ER rev5.3 has not yet been applied to the canonical ER baseline.

## 2. Persisted Identity/branch work prepared

- `ServiceFlowDbContext` now derives from `IdentityDbContext<ServiceFlowUser, ServiceFlowRole, Guid>`.
- Identity model types are in Infrastructure; table/column names map to `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, and `user_tokens`.
- Persisted `branches` and `user_branch_access` entities and mappings are included.
- `users.branch_id` remains nullable; the primary access row is created with `access_scope IS NULL` in the seed transaction.
- Identity schema version 2 is selected consistently for runtime and design-time model construction; passkeys remain deferred.
- `InMemoryUserStore` and API-local duplicate user type were removed from the work copy. Role claims are provided by the standard Identity role store.
- `users.status = 'ACTIVE'` is enforced by the custom `SignInManager` at sign-in.
- The seed creates/validates the branch, Administrator role, user and primary access row within one transaction. Existing-user access repair/first assignment locks `users FOR UPDATE` before changing the primary access invariant.
- Identity relationships use unidirectional FKs without introducing custom CLR navigation collections; FK deletion is `RESTRICT`.

## 3. Prepared migrations

1. `20261213120000_AddPersistedIdentityAndBranches` — follows the existing G3 equipment activity migration and creates branches, users, roles, Identity support tables and `user_branch_access`.
2. `20261213130000_AddClientIdempotencyRecords` — follows persisted Identity and defines the G5 table, exact partial unique index names, expiry index, FK `RESTRICT` and ER checks.

The Identity migration's historical target model excludes the G5 table; the following G5 migration and current model snapshot include it. This ordering is intentional.

## 4. Current implementation boundary

The `ClientIdempotencyRecord` entity and EF configuration exist, and an ordered G5 schema migration has been prepared. The complete G5 request path is **not** implemented yet: HTTP key parsing, JCS canonicalization/fingerprint computation, advisory-lock coordinator, pre-advisory authorization/locking, replay/conflict behavior, `23505` savepoint retry, response capture/replay, cleanup job and the 85 PostgreSQL acceptance scenarios remain outstanding.

No `POST /categories`, `POST /models`, `POST /customers`, `POST /customers/{id}/contacts`, `POST /service-requests`, or `POST /assets` endpoint was added by this work.

## 5. Verification status and blockers

Static checks performed in the preparation environment:

- ZIP source and accepted document SHA256 values were independently verified before editing.
- Project files parse as XML.
- C# delimiter scan across source and test files reports no unbalanced braces/brackets/parentheses.
- No stale references to the removed `InMemoryUserStore`, API-local `ServiceFlowUser`, or removed custom claims factory remain.

Not performed:

- `dotnet restore`, `dotnet build`, or `dotnet test` (the environment has no .NET SDK/runtime executable).
- EF migration generation/validation by `dotnet ef`.
- Migration application, rollback or PostgreSQL integration tests (the environment has no PostgreSQL client/server or Docker).
- Any of the 85 mandatory PostgreSQL 18 tests.

Therefore the migration source is manually prepared and statically reviewed, not generated or verified by EF tooling. Do not treat this status file as evidence that Identity has been persisted in a database or that ER rev5.3/G5 is closed.

## 6. Preserved boundaries

- S0 r2 and accepted G5 decision/spec/criteria/plan files are not rewritten.
- Existing G3 implementation was retained; no G3 scope was added.
- `POST /assets`/`RegisterAsset` remains blocked by Gate R1.
- G7b remains deferred; S2/S3 are not unlocked by G5 acceptance.
- No production database or deployment changes.
- No commit, push, merge, PR, or remote Git ref changes.

## 7. Дополнительная проверка и инструкция

- Добавлен `docs/m3/g5-persisted-identity-verification-runbook-2026-12-13.md` с безопасной последовательностью restore/build, полным disposable PostgreSQL 18 тестированием, поэтапным применением миграций и seed Identity.
- `PostgreSqlMigrationTests` теперь явно сверяет полный ожидаемый список четырёх миграций, наличие таблиц G3/Identity/G5, отсутствие passkey-таблицы и наличие точных G5 индексов; после этого тест откатывает disposable БД до `0`.
- Этот тест изменён, но не запускался. Среда по-прежнему не содержит .NET SDK, PostgreSQL client/server или Docker; сборка, EF design-time validation, миграционное применение и PostgreSQL тесты не подтверждены.


## Follow-up verification fixes

Applied to this prepared working copy after the first external build/test report:

- `IdentityModelTests` reads relational check-constraint metadata from `context.GetService<IDesignTimeModel>().Model`, as required by EF Core 10; runtime model metadata remains used for the runtime model assertions.
- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` is aligned to 10.0.16.
- All direct `Microsoft.Extensions.DependencyInjection.Abstractions` references in the solution are aligned to 10.0.16 to avoid the reported NU1605 downgrade.

These source changes are not yet independently built here. PostgreSQL 18 migration/seed/concurrency tests and the 85 G5 acceptance scenarios remain unexecuted.

## 8. G5 runtime implementation round (2026-12-13, continuation)

Implemented on top of the verified `fixed-v2` copy:

- `ServiceFlow.Infrastructure.Idempotency`: `IdempotencyKey`, `CanonicalJson` (RFC 8785/JCS with duplicate-key rejection and IEEE 754 number serialization), `RequestFingerprint` (`fp-v1` byte format), `IdempotencyLockKey` (`g5-v1` byte format + `pg_try_advisory_xact_lock`), `G5IdempotencyService` (transactional coordinator: pre-advisory `FOR SHARE` with 2s `lock_timeout`, role/access/branch checks, advisory lock, exact record read, replay/conflict, expired-record delete, `SAVEPOINT g5_business`/`g5_retry`, `23505`-by-index handling, response storage with `clock_timestamp()` pair, commit/rollback ownership), `G5Exception`, `G5Models`.
- `ServiceFlow.Api.Idempotency`: `G5BodyCaptureMiddleware` (1 MiB limit), `G5RequestValidation`, `G5HttpResult`/`G5ErrorResult`, `IdempotencyCleanupService` (hourly delete of expired records).
- Endpoints: `POST /api/v1/equipment/categories` and `POST /api/v1/equipment/models` with mandatory `Idempotency-Key`, GLOBAL scope, Administrator role, replay and conflict semantics; OpenAPI skeleton documents both paths with `x-requires-idempotency-key: true`.
- EF tooling: `Microsoft.EntityFrameworkCore.Design` aligned to `10.0.16` in `ServiceFlow.Api` and `ServiceFlow.Infrastructure`; local tool manifest `.config/dotnet-tools.json` pins `dotnet-ef 10.0.16` (`dotnet tool restore` verified).

Verification performed in this round:

- `dotnet build ServiceFlow.sln -c Release`: 0 errors, 0 warnings.
- Unit tests: 18/18 passed.
- Integration tests without a database: 57 passed, 11 skipped (0 failed); the 11 skipped are PostgreSQL-only.
- G5 conformance vectors: 8/8 passed (fingerprint vectors 1–2, lock-key vectors 1–4, duplicate-key rejection, key-format rejection).
- `dotnet list package --vulnerable --include-transitive`: no vulnerable packages.

Still unexecuted (unchanged): PostgreSQL 18 migration application, seed/concurrency tests, the 85 acceptance scenarios, and an end-to-end HTTP replay run. `POST /assets` remains blocked by Gate R1; G7b, S2 and S3 are not unlocked; no commit, push, merge or PR was performed.
