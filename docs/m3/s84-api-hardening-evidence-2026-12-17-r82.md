# ServiceFlow r82 — S8.4 API hardening: health, rate limiting, complete OpenAPI

- **Ревизия:** r82 (review candidate), 2026-12-17
- **База:** r81 (`A:\serviceflow-platform-v0.1-r81-2026-12-17.zip`)
- **Основание:** продолжение плана владельца после r81 (S7.1): S8.4 «API hardening: health, rate limit, полная OpenAPI-документация» не зависит от открытых gates (G7b/G10/G11/G13, G4/G6a, G8, G6b/G12b).
- **Статус:** кандидат на ревью; **не v1.0.0**. Схема БД и миграции (25) не менялись.

## 1. Что добавлено

### 1.1. Rate limiting (`src/ServiceFlow.Api/RateLimiting/ServiceFlowRateLimiting.cs`)

- Глобальный фиксированный лимитер (`AddRateLimiter` + `app.UseRateLimiter()` после `UseAuthentication`, до `UseAuthorization`) применяется к каждому `/api/*` запросу: ключ раздела — id аутентифицированного пользователя (`ClaimTypes.NameIdentifier`), для анонимных — IP клиента; окно 60 с, по умолчанию `RateLimiting:Api:PermitLimit = 600`.
- `/api/v1/auth/login` исключён из глобального лимитера и использует именованную политику `login` по IP: `RateLimiting:Login:PermitLimit = 20` за 60 с.
- `/health*` и `/openapi/*` не лимитируются. `RateLimiting:Enabled = false` отключает лимитер (тесты/локально).
- Отказ: `429`, заголовок `Retry-After` (секунды ≥ 1), тело в едином формате `ApiErrorResponse` — `{ "error": { "code": "too_many_requests", "message": "Too many requests. Retry later.", "traceId": "…" } }` (новый `ApiErrorFactory.TooManyRequests`).
- Настройки по умолчанию добавлены в `appsettings.json` (`RateLimiting:Enabled/Api/Login`).

### 1.2. Health checks (`src/ServiceFlow.Api/Health/DatabaseHealthCheck.cs`)

- `/health` — liveness без зависимостей (поведение прежнее: `200 Healthy` без БД), `/health/live` — тот же liveness-алиас.
- `/health/ready` — readiness: `DatabaseHealthCheck` (тег `ready`, `SELECT 1` через `ServiceFlowDbContext`), при недоступной БД `503 Unhealthy`; проверка зарегистрирована в `AddServiceFlow()` (`AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])`).

### 1.3. Полная OpenAPI-документация (`src/ServiceFlow.Api/OpenApi/OpenApiSkeleton.cs`)

- `/openapi/v1.json` заменён полным документом OpenAPI 3.1: **88 путей / 105 операций** — все маршруты `OperationsEndpoints` (включая repair-tasks, work-logs, appointments, estimates, notifications, reservations, audit) и `EquipmentEndpoints`, маршруты auth, health (`/health`, `/health/live`, `/health/ready`), `/openapi/v1.json`.
- Для каждой операции: `tags` (с описаниями), `summary`, уникальный `operationId`, `x-allowed-roles` (список ролей, `authenticated` или `anonymous`; для мутирующих маршрутов каталога оборудования — `["Administrator"]` по endpoint filter), `security` (`cookieAuth`, пусто для публичных), path-параметры (`uuid`), обязательный заголовок `Idempotency-Key` на 9 G5 create-маршрутах, необязательный `RepairTask-Key` на `POST /work-orders/{id}/repair-tasks`, ответы успеха и стандартные ошибки (400/401/403/409/429 для защищённых; 201 для create, 204 для logout), `components.schemas.ApiErrorResponse`, `components.securitySchemes.cookieAuth`.

## 2. Тесты

- `tests/ServiceFlow.IntegrationTests/Contract/ApiContractTests.cs` (+2 факта): `OpenApiDocument_IsValid_and_operations_are_unique` (105+ операций, уникальные `operationId`, `summary`, `x-allowed-roles`, `security`, непустые `responses`); `OpenApiDocument_CoversExactlyEveryMappedRoute` — сравнение `OpenApiSkeleton.Json` с живым `EndpointDataSource` (нормализация `{id:guid}` → `{id}`): нет пропущенных и нет лишних операций (проверено 105 = 105).
- `tests/ServiceFlow.IntegrationTests/Contract/RateLimitingTests.cs` (+3 факта): лимит API (3/окно) — 3×`200`, затем `429` с `application/json`, `Retry-After` ≥ 1 и `error.code = too_many_requests`; `/health` и `/health/live` остаются `200`; `/api/v1/customers` после лимита тоже `429`; отдельная политика `login` (2/окно): два входа не 429, третий — `429`, а `/auth/csrf` продолжает работать; `RateLimiting:Enabled=false` снимает лимит.
- `ApiSmokeTests` (+1): `/health/live` → `200 Healthy`, `/health/ready` без БД → `503 Unhealthy`, `/health` по-прежнему `200 Healthy` без БД.
- `HealthReadinessIntegrationTests` (+1, `[PostgresFact]`): с реальной PostgreSQL `/health/ready` и `/health/live` → `200 Healthy`.
- `PostgreSqlMigrationTests` без изменений (25 миграций; схема не менялась).

## 3. Проверки r82

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (25 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **78/78 passed** (r81: 78; без изменений) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **295/295 passed** (r81: 288; +7) |
| Integration без `SERVICEFLOW_CONNECTION` | 89 passed, 206 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |
| Python / frontend | не перепроверялись (код не менялся) |

## 4. Инварианты

- Шесть принятых G5-документов не изменялись; G5 `Idempotency-Key` не расширялся.
- Открытые gates не закрывались: G4/G6a (Proposed, r80), G8, G6b, G7b, G10, G11, G12b, G13. S8.2 (audit), S8.5 (вложения), S8.6 (retention), S6/S7.3, S5.4, S9, S10, P0–P4 не начаты/заблокированы.
- Миграции на непустую БД не применялись; Git/CI/Production не затрагивались.

## 5. Остаётся

- S8: S8.2 audit hardening (append-only политика, покрытие `request_id` — без G11), S8.5 вложения (G10), S8.3 RBAC/филиалы (G7b), S8.6 retention (G11/G13).
- S6/S7.3 — после принятия G4/G6a (ответы владельца/1С на вопросы `g4-onec-http-contract-rev1.md`).
- S5.4 (G8), S9, S10 (G6b/G12b), P0–P4, Release v1.0.0. Формальное принятие r82 — отдельно.
