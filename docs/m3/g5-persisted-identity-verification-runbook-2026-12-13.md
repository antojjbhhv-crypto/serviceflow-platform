# G5 — runbook для проверки persisted Identity и миграций (2026-12-13)

- **Статус:** подготовленная инструкция; команды не выполнялись в текущей среде
- **Область:** локальная/disposable PostgreSQL 18 только
- **Не является:** подтверждением успешной сборки, применения миграций, прохождения тестов или закрытия G5

## 1. Предварительные условия

1. .NET SDK 10.x установлен.
2. Доступен PostgreSQL 18.
3. Используется отдельная тестовая БД и отдельный тестовый пользователь с правами `CREATEDB`/`DROP DATABASE`, поскольку `DisposablePostgresDatabase` создаёт и удаляет временные БД.
4. `SERVICEFLOW_CONNECTION` указывает на тестовый PostgreSQL 18, а не на production и не на БД с пользовательскими данными.
5. Сначала выполняется `dotnet restore`, затем Release build.

Пример PowerShell (заменить параметры подключения локальными значениями; не сохранять пароль в репозитории):

```powershell
$env:SERVICEFLOW_CONNECTION = "Host=127.0.0.1;Port=5433;Database=serviceflow_test_admin;Username=serviceflow_test;Password=<LOCAL_TEST_PASSWORD>"

dotnet restore ServiceFlow.sln
dotnet build ServiceFlow.sln --no-restore --configuration Release
dotnet test ServiceFlow.sln --no-build --configuration Release --nologo
```

Тесты с атрибутом `PostgresFact` пропускаются, если `SERVICEFLOW_CONNECTION` отсутствует. Пропуск не считается приёмкой. Пользователь БД должен иметь возможность создать и удалить отдельные тестовые БД; не выдавать эти права production-пользователю приложения.

## 2. Ожидаемый порядок миграций

Ожидаемый полный список:

1. `20261211075239_InitialCreate` — исторически пустая InitialCreate.
2. `20261212105235_AddEquipmentCatalogActivity` — G3 EquipmentCategory/EquipmentModel.
3. `20261213120000_AddPersistedIdentityAndBranches` — `branches`, `users`, `roles`, Identity support tables, `user_branch_access`.
4. `20261213130000_AddClientIdempotencyRecords` — G5 `client_idempotency_records`.

`PostgreSqlMigrationTests.All_migrations_apply_in_order_and_roll_back_on_disposable_database` проверяет порядок, применение полного набора, наличие таблиц/индексов и откат на disposable-БД. До её успешного выполнения миграции считаются подготовленными вручную, а не подтверждёнными EF/PostgreSQL.

## 3. Применение на отдельной тестовой БД

После успешных restore/build сначала проверить список миграций:

```powershell
dotnet ef migrations list --project src/ServiceFlow.Infrastructure --startup-project src/ServiceFlow.Api
```

Для явной проверки поэтапного применения на пустой disposable-БД:

```powershell
dotnet ef database update 20261212105235_AddEquipmentCatalogActivity --project src/ServiceFlow.Infrastructure --startup-project src/ServiceFlow.Api
dotnet ef database update 20261213120000_AddPersistedIdentityAndBranches --project src/ServiceFlow.Infrastructure --startup-project src/ServiceFlow.Api
dotnet ef database update 20261213130000_AddClientIdempotencyRecords --project src/ServiceFlow.Infrastructure --startup-project src/ServiceFlow.Api
```

Каждая команда использует `SERVICEFLOW_CONNECTION`; перед запуском повторно проверить, что она указывает на disposable-БД. Не выполнять эти команды против production.

## 4. Seed Identity

Для проверки startup seeder задаются временные переменные среды (не записывать реальные значения в `appsettings*.json` или Git):

```powershell
$env:Authentication__SeedUserName = "seed-admin"
$env:Authentication__SeedPassword = "<LOCAL_TEST_PASSWORD>"
$env:Authentication__SeedDisplayName = "Seed Administrator"
$env:Authentication__SeedEmail = "seed-admin@example.test"
$env:Branches__SeedCode = "TEST-BRANCH"
$env:Branches__SeedName = "Test Branch"
$env:Branches__SeedDisplayTimezone = "UTC"
```

Seeder должен создавать/проверять филиал, роль Administrator, пользователя и строку основного `user_branch_access` с `access_scope IS NULL` одной транзакцией. Для существующего пользователя изменение/восстановление строки доступа выполняется после `users FOR UPDATE`; неактивного пользователя и неявное переназначение филиала seeder не выполняет.

## 5. Граница текущего среза

Даже после успешной проверки persisted Identity и применения G5 schema migration полный G5 ещё не закрыт. В текущем срезе отсутствуют реализация request `Idempotency-Key`/JCS fingerprint/advisory lock/replay/conflict/savepoint retry/response replay/cleanup и полный набор 85 PostgreSQL acceptance scenarios. G5 create POST routes не публикуются, пока этот контракт не реализован и не проверен. `POST /assets` остаётся под Gate R1; G7b и отдельное разблокирование S2/S3 не затрагиваются.
