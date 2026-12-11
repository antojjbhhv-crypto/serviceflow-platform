# ServiceFlow — S1 Test Strategy

- **Статус:** Draft for S1
- **Дата:** 2026-12-11
- **Основание:** Implementation Roadmap rev 0.4; M1 rev 1.1; M2 rev 1.4; результаты 3A/3B
- **Границы:** тестовая стратегия; код, SQL, миграции и baseline не изменяются

## 1. Уровни

| Уровень | Что проверяет | Где | Зависимость |
| --- | --- | --- | --- |
| Unit | `SharedKernel`: `Money`, `EntityId`, `Entity`, `AggregateRoot`, доменные события | `ServiceFlow.UnitTests` | Нет |
| Architecture | Границы проектов, namespaces, composition root, отсутствие запрещённых зависимостей | `ServiceFlow.IntegrationTests/Architecture` | Нет БД |
| Contract | JSON-формат ошибок и OpenAPI skeleton | `ServiceFlow.IntegrationTests/Contract` | Нет БД |
| API smoke | Запуск API, `/health`, `/openapi/v1.json`, auth endpoints | локальный запуск | Нет БД |
| DB integration | EF Core, миграции, транзакции, PostgreSQL 18 | `ServiceFlow.IntegrationTests/Persistence` | PostgreSQL 18 + `SERVICEFLOW_CONNECTION` |
| E2E | Пользовательские сценарии | позже | Полный стек |

## 2. Обязательные проверки S1

- `dotnet build ServiceFlow.sln` — 0 ошибок.
- `dotnet test ServiceFlow.sln` — все unit и architecture тесты проходят.
- 42 исходных architecture-теста 3B сохраняются.
- `/health` отвечает 200 без подключения к БД.
- `/openapi/v1.json` отдаёт валидный JSON skeleton.
- Ошибки API имеют единый формат `{ "error": { "code", "message", "traceId" } }`.
- Login/logout проверяются на in-memory Identity store; PostgreSQL-проверки выполняются отдельным DB-набором.
- CSRF: запрос без токена для POST отклоняется; после смены анонимного пользователя на аутентифицированного клиент получает новый токен.
- Seed-пользователь создаётся только при явно заданных `Authentication:SeedUserName` и `Authentication:SeedPassword`.
- Миграция `InitialCreate` применяется и откатывается на одноразовой БД PostgreSQL 18.
- `TransactionHelper` коммитит успешную операцию и откатывает операцию с исключением.
- Если rollback сам завершается исключением, исходное исключение операции сохраняется, а rollback exception записывается в `Exception.Data["TransactionRollbackException"]`; сценарий проверяется отдельным PostgreSQL integration test.
- `AddServiceFlowPersistence` регистрирует `ServiceFlowDbContext`, `IUnitOfWork` и `TransactionHelper` при наличии строки подключения и не регистрирует их без неё.

## 3. Отложенные проверки

- SQL constraints, partial unique, exclusion, concurrency — после появления схемы.
- Identity persistence в PostgreSQL — после замены in-memory store на EF store.
- Полный набор E2E — после S7/S9.

## 4. CI

- Workflow `.github/workflows/ci.yml` выполняет restore, Release build и test.
- Удалённый запуск не выполняется до отдельного разрешения.
- `docs/reviews/` не добавляется в Git.
- Секреты и seed-пароли не коммитятся; seed задаётся через конфигурацию/переменные окружения.

## 5. Критерий готовности S1

S1 считается выполненным, когда build и тесты зелёные, architecture-тесты сохранены, API запускается без БД, контракт ошибок/OpenAPI и базовая Identity/cookie/CSRF/roles работают, а EF Core/Npgsql, `ServiceFlowDbContext`, транзакционный helper и миграционный контур на PostgreSQL 18 проверены. DB-тесты выполняются при заданном `SERVICEFLOW_CONNECTION` и пропускаются с явной причиной без него.
