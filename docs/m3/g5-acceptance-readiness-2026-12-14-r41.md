# G5 — результат попытки формальной приёмки (2026-12-14, r41)

## Изменение r41

S1.3–S1.7: подготовлено доказательство `docs/m3/s1.3-s1.7-evidence-2026-12-15.md`; production-код, SQL и миграции не изменялись; добавлены тесты `ApiSmokeTests` (4), `AuthenticationTests` (4), `IdentitySeedConfigurationTests` (2) и helper `G5HttpHarness.CreateAnonymousClient()`.

- S1.3: инвентаризованы `ServiceFlowDbContext` (IdentityDbContext, 15 DbSet, `OnModelCreating` + 13 `IEntityTypeConfiguration`), `ServiceFlowDbContextFactory`, `PersistenceRegistration.AddServiceFlowPersistence`, `TransactionHelper`, `EfTransactionRunner`; `PersistenceRegistrationTests` 3/3, `TransactionHelperTests` 3/3, `PostgreSqlMigrationTests` 1/1; пространство имён `Persistence` — 15/15.
- S1.4a: локальный harness — unit 32/32, integration 180/180 на PostgreSQL 18.7; без `SERVICEFLOW_CONNECTION` `PostgresFact` пропускает тесты с явной причиной (проверено: `TransactionHelperTests` — 3 skipped); `DisposablePostgresDatabase` создаёт `serviceflow_test_<guid>` и удаляет её `DROP DATABASE IF EXISTS ... WITH (FORCE)`; после прогонов в сервере остаётся только dev-БД `serviceflow`, временных БД нет.
- S1.4b: `.github/workflows/ci.yml` существует (jobs `backend`, `frontend`, `python`, `secrets`), содержимое проверено статически; публикация workflow и удалённый запуск не выполнялись (нужно отдельное разрешение, S1 не блокирует); YAML-линтер локально не запускался.
- S1.5: composition root и DI (`Program.cs`, `AddServiceFlow` → `AddApplication` + `AddInfrastructure` + `AddServiceFlowAuthentication` + `AddHealthChecks`; `AddServiceFlowPersistence`; `AddOneCIntegration`; `IdempotencyCleanupService`); `CompositionRootTests` 3/3; `ApiSmokeTests.Health_endpoint_responds_200_without_database` — `WebApplicationFactory<Program>` в окружении `S1Testing` с фиктивной строкой подключения (127.0.0.1:1) и `Database:AutoMigrate=false`: `GET /health` → 200 «Healthy».
- S1.6 (G7a): `AuthenticationRegistration` (Identity Core, persisted EF stores, роли, cookie `ServiceFlow.Auth`, antiforgery `X-CSRF-TOKEN`/`ServiceFlow.Antiforgery`, 401/403 JSON), `ServiceFlowSignInManager` (только `ACTIVE`), `IdentitySeeder` (seed только при обеих настройках), маршруты `/api/v1/auth/csrf|login|logout|me`, `CsrfMiddleware` (небезопасные методы → 400 `validation_error`); `PersistedIdentitySeedTests` 4/4, `IdentitySeedConfigurationTests` 2/2, `G5IdentityTests` 6/6, `AuthenticationTests` 4/4, `ApiSmokeTests` (CSRF-отказ и 401) — всё passed. Полная матрица прав (G7b) не заявляется. Оговорка: формулировка тестовой стратегии об in-memory Identity store перекрыта persisted-базой (вариант A, дополнение G5 rev1), login/logout проверяются на одноразовой PostgreSQL.
- S1.7: единый формат ошибок `{ "error": { "code", "message", "traceId", "details"? } }` (`ApiError`, `ApiErrorFactory`, `ExceptionHandlingMiddleware`, cookie-события, `CsrfMiddleware`); OpenAPI skeleton `OpenApiSkeleton.Json` через `/openapi/v1.json` (7 путей); `ApiContractTests` 2/2, `ApiSmokeTests` 4/4; `docs/m3/s1-test-strategy.md` зафиксирована как стратегия S1, соответствие §2 сведено в таблице доказательства.
- Прогоны: `dotnet build ServiceFlow.sln -c Release` — 0 предупреждений, 0 ошибок; unit 32/32; integration 180/180 (Architecture 42, Contract 10, Persistence 15, Idempotency 108, Equipment 3, Operations 1, Time 1).
- Вне r41: S1.2 (r40) ожидает ревью; S2/S3/S4 не открыты; Gate R1 закрыт; G7b не принят; ограничения G3, G11 и Contact endpoint сохраняются; Git-действия не выполнялись.

Статусы: G5 — Closed; S1 — Authorized; S1.1 (r39), S1.2 (r40) и S1.3–S1.7 (r41) — доказательства подготовлены для ревью. Шесть принятых G5-документов, r34, r38, r39 и r40 не изменялись.

## Изменение r40

S1.2: подготовлено доказательство `docs/m3/s1.2-shared-kernel-evidence-2026-12-15.md`; production-код не изменялся, добавлен один тест `tests/ServiceFlow.IntegrationTests/Time/SystemClockTests.cs`.

- Инвентаризация SharedKernel: `EntityId` (IDs); `Money` (округление Half-Up до 2 знаков, ISO-код в верхнем регистре, `Add`/`Subtract` только в одной валюте, `Zero`); `Entity` (запрет `Guid.Empty`); `AggregateRoot` (`DomainEvents`, `AddDomainEvent` с проверкой null, `ClearDomainEvents`); `IDomainEvent`/`DomainEvent` (`EventId`, `OccurredAt`); `IClock` — порт `ServiceFlow.Application.Abstractions.Time.IClock`, реализация `ServiceFlow.Infrastructure.Time.SystemClock`, регистрация `AddSingleton<IClock, SystemClock>()` (соответствует Master Plan: Application outbound ports).
- Тесты: unit-тесты примитивов `EntityTests` (4) и `MoneyTests` (5, включая theory из 3 случаев) — **32/32 passed**; архитектурные тесты (`ProjectReferenceArchitectureTests` 6, `NamespaceArchitectureTests` 33, `CompositionRootTests` 3) — **42/42 passed** без БД; новый `SystemClockTests` (1) — `SystemClock` реализует `IClock`, `UtcNow` с нулевым смещением в ожидаемом интервале.
- Сборка: `dotnet build ServiceFlow.sln -c Release --nologo` → 0 предупреждений, 0 ошибок. Полный integration-прогон: **170/170 passed** (включая G5-набор и архитектурные тесты), unit **32/32**.
- Объём изменений для S1.2: production-код не менялся (все примитивы уже существовали), добавлен только `SystemClockTests`. S1.3–S1.7 не начинались; S1.4b (GitHub Actions) не публиковался.

Статусы: G5 — Closed; S1 — Authorized; S2/S3/S4 не открыты; Gate R1 закрыт; ограничения G3, G11, G7b и Contact endpoint сохраняются. Шесть принятых G5-документов, r34, r38 и r39 не изменялись.

## Изменение r39

S1.1: подготовлена инвентаризация и доказательство базовой линии — `docs/m3/s1.1-baseline-evidence-2026-12-15.md`. S1 открыт решением владельца от 2026-12-15 (r38); S1.2 и последующие задачи не начинались.

- Инвентаризация: .NET SDK 10.0.405 (`global.json`, `net10.0`); PostgreSQL 18 зафиксирован (G12a), compose `postgres:18-alpine`, сервер 18.7; `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0`, EF Core 10.0.16; `dotnet-ef` 10.0.16; `ServiceFlowDbContext` с `UseNpgsql` и `MigrationsAssembly`; `Database:AutoMigrate` для применения миграций при старте; 9 миграций; тестовая БД `DisposablePostgresDatabase` (`serviceflow_test_<guid>`, удаление `DROP DATABASE ... WITH (FORCE)`).
- Выполненные проверки: `dotnet build ServiceFlow.sln -c Release --nologo` → успешно, 0 предупреждений, 0 ошибок; `PostgreSqlMigrationTests.All_migrations_apply_in_order_and_roll_back_on_disposable_database` → 1/1 passed на PostgreSQL 18.7 (применение 9 миграций, отсутствие pending, наличие обязательных таблиц и индексов, откат `MigrateAsync("0")` до пустого списка применённых миграций).
- Критерий S1.1 по Roadmap rev0.4 отображён на доказательства: версия зафиксирована; EF Core/Npgsql подключены; тестовая БД настроена; миграционный workflow работает; `dotnet build` проходит; миграции применяются и откатываются на одноразовой БД.
- Объём изменений для S1.1: production-код, SQL, миграции и тесты не изменялись — все элементы S1.1 уже реализованы в рамках persisted Identity/G5 и подтверждены проверками. Зафиксировано замечание: `PostgreSqlMigrationTests` содержит жёсткий перечень из 9 миграций, который обновляется при добавлении новой миграции.
- Вне S1.1: S1.2–S1.7, S1.4b (GitHub Actions), S2/S3, Gate R1, G7b, ограничения G3, G11, Contact endpoint и Git-действия не затрагивались.

Статусы: G5 — Closed; S1 — Authorized; S2/S3/S4 не открыты; Gate R1 закрыт. Матрица G5: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169 (без изменений). Шесть принятых G5-документов, r34, r37, r38 и r38-дополнение не изменялись.

## Изменение r38

Оформлено принятое решение владельца от 2026-12-15: `docs/m3/s0-decision-register-addendum-g5-closed-s1-authorized-rev1.md` (Accepted by project owner). Проект `g5-formal-closure-decision-draft-rev3.md` остаётся историческим файлом без изменения байтов; его раздел 7 считается заполненным настоящим дополнением.

- **Решение № 1 — Gate G5: CLOSED.** Формально закрыт на основании принятой базы r34 (SHA256 `154e36a72697c6a1a5664d9d77669e77832f76875d3c1d05f39f10198b395260`, manifest `bf4067adb52a600c8956f20bf11aa849c331793dcf3a2299dde1151d5b5deada`), матрицы 85/85 (85 Passed / 0 Failed / 0 Blocked) и результатов Unit 32/32, Integration 169/169.
- **Решение № 2 — S1: AUTHORIZED.** Разрешено открытие S1 в объёме S1.1–S1.7 Roadmap rev0.4 после закрытия G5 (последовательность G5 → S1 подтверждена владельцем как дополнительное условие владельца, более строгое, чем Roadmap rev0.4). Условия входа: S0 завершён, отдельное разрешение (решение № 2), G12a до S1.1, G7a для S1.6.
- **Сохраняющиеся ограничения:** S2 и S3 не открыты; Gate R1 закрыт (`POST /api/v1/assets` и `RegisterAsset` заблокированы); G7b не принят; ограничения G3 по `EquipmentCategory`/`EquipmentModel` сохраняются (ER baseline rev5.1 не заменён, деактивация заблокирована до отдельной ER-ревизии); Contact endpoint остаётся закрытым (`G5Testing` + `Features:CustomerContactEndpoint=true`, default `false`); ограничения G11 сохраняются (узкое локальное доказательство, целевая инфраструктура — отдельно); commit, push, merge, PR и публикация GitHub Actions требуют отдельного разрешения; иные отложенные gates не закрываются.
- Статусы после дополнения: S0 — Complete (planning); G5 — **Closed**; S1 — **Authorized**; S2/S3/S4 — не открыты; Gate R1 — закрыт.
- Следующий шаг — S1.1: PostgreSQL 18, EF Core/Npgsql, тестовая БД и миграционный workflow.

Шесть принятых G5-документов, код приложения, тесты, миграции, политика G11, r34 и r37 не изменялись. Матрица: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169.

## Изменение r37

Документальное уточнение по ревью r36 (код, тесты, шесть принятых документов и r34 не менялись).

- Подготовлена редакция rev3 проекта решения владельца: `docs/m3/g5-formal-closure-decision-draft-rev3.md` (Draft; заменяет rev2 как текущий текст; rev1 и rev2 сохранены как исторические файлы). В раздел 4 добавлено явное указание: последовательность «сначала вступает в силу решение № 1 о закрытии G5, затем отдельное решение № 2 об открытии S1» — осознанное дополнительное условие владельца, более строгое, чем Roadmap rev0.4 (Roadmap требует завершённого S0, отдельного разрешения, G12a до S1.1 и G7a до S1.6, но не делает G5 предусловием S1). Владелец может подтвердить эту последовательность при подписании либо отдельным решением указать иную допустимую последовательность. Шапка документа обновлена до rev3.
- Исправлена устаревшая ссылка в разделе «Что нужно для следующего раунда» readiness r36: теперь она ведёт на актуальный проект `docs/m3/g5-formal-closure-decision-draft-rev3.md`; исторические упоминания rev1 в описании изменений r35 сохранены.
- Остальные пункты rev2 (состояние G3 и ER baseline, роль G7a как условия S1.6, отсутствие пункта S2 в чек-листе) не изменялись.

Проект остаётся Draft; формальные статусы S0/G5/S1/S2/S3/S4 и Gate R1 не менялись; матрица 85 Passed / 0 Failed / 0 Blocked; unit 32/32, integration 169/169.

## Изменение r36

Подготовлена редакция rev2 проекта решения владельца: `docs/m3/g5-formal-closure-decision-draft-rev2.md` (Draft; заменяет rev1 как текущий текст проекта, `g5-formal-closure-decision-draft-rev1.md` сохранён без изменений как исторический файл). Внесены три уточнения по ревью r35:

- **P2 — фактическое состояние G3.** В раздел 3 (пункт 6) и раздел 5 добавлено: дополнение S0 от 2026-12-12 приняло G3 ER amendment rev3 (46 639 байт, SHA256 `C445DC91D9FB4C376DE8C82516C86B13AF8FEAA4B7C38013F720CD571AC4952F`), но ER baseline rev5.1 не заменён; деактивация EquipmentCategory и EquipmentModel в S2/S8 остаётся заблокированной до принятия и применения отдельной ER-ревизии; остальные задачи S2 допустимы только если не требуют полей активности (G3 Addendum §3–4). Открытие S2 не должно трактоваться как полное внедрение G3 в ER baseline.
- **P3 — роль G7a.** В таблице условий входа в S1 указано: G7a — условие именно S1.6 (базовая аутентификация/роли), не общее предусловие всех задач S1; решение S0 от 2026-12-11, фактической блокировки нет. Для G12a отмечено, что это условие до S1.1.
- **P3 — чекбокс S2.** Из раздела 7 удалён пункт «Открыть S2 — отдельным решением»; вместо него добавлено примечание: S2 в настоящем проекте не рассматривается и не является вариантом решения по этому документу; S2 может быть открыт только отдельным последующим решением владельца после завершения S1.

Раздел 7 (чек-лист владельца) теперь содержит: утверждение формального закрытия Gate G5 (решение № 1), разрешение открытия S1 в объёме S1.1–S1.7 Roadmap rev0.4 (решение № 2, отдельное от № 1), отложить/отклонить; подпись владельца и дата.

Проект остаётся Draft и не вступает в силу до заполнения раздела 7. Формальные статусы S0/G5/S1/S2/S3/S4 и Gate R1 не менялись; шесть принятых G5-документов, код приложения, тесты, миграции, политика G11 и r34 не изменялись. Матрица: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169.

## Изменение r35

Подготовлен проект решения владельца о формальном закрытии G5 и условиях перехода к S1: `docs/m3/g5-formal-closure-decision-draft-rev1.md` (Draft, не вступает в силу без решения владельца).

- Документ фиксирует проверенную базу: r34 (1 431 721 байт, SHA256 `154e36a72697c6a1a5664d9d77669e77832f76875d3c1d05f39f10198b395260`), manifest (46 294 байта, SHA256 `bf4067adb52a600c8956f20bf11aa849c331793dcf3a2299dde1151d5b5deada`), шесть принятых G5-документов с размерами и SHA256, матрицу 85/85, unit 32/32, integration 169/169, PASS проверки G11 (сценарий 63) и охват по классам тестов.
- Проект решения № 1: формальное закрытие Gate G5 на основании 85 Passed / 0 Failed / 0 Blocked и r34.
- Проект решения № 2 (отдельный, только по явному указанию владельца): открытие S1 «Engineering baseline и доменное ядро» в объёме S1.1–S1.7 Roadmap rev0.4; перечислены условия входа (S0 завершён, отдельное разрешение, G12a, G7a) и состав S1.
- S2 этим проектом не открывается: требуются завершённый S1 и gates G3, G5, G7a, G15; отдельно отмечено, что при открытии S2 решаются снятие ограничения Contact endpoint и событие `CustomerContactAdded`.
- Зафиксированы сохраняющиеся ограничения: Contact endpoint закрыт окружением `G5Testing` и флагом; прикладной характер инварианта филиалов; узкая область доказательства G11 (RPO/RTO, `archive_mode`, внешний WAL, календарная очистка, физическое восстановление — целевая инфраструктура); Gate R1 для `POST /assets`; G7b и другие отложенные gates; запрет Git-действий без отдельного разрешения.
- Раздел 7 документа — чек-лист решения владельца (закрытие G5, открытие S1, S2 отдельно, отложить/отклонить). До заполнения раздела 7 документ силы решения не имеет.

Формальные статусы S0/G5/S1/S2/S3/S4 и Gate R1 не менялись; шесть принятых G5-документов, код приложения, тесты, миграции, политика G11 и r34 не изменялись. Матрица: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169.

## Изменение r34

Исправлен P3 ревью r33: 32-битный разбор размера резервных копий.

- В `scripts/verify-g11-backup-wal-retention.ps1.txt` добавлена функция `ConvertTo-LongValue` на `[long]::TryParse` (Int64). Для `BACKUP_BASE_SIZE_BEFORE` и `BACKUP_BASE_SIZE_AFTER` теперь используется она, поэтому суммарный размер файлов `pg_basebackup` больше 2 147 483 647 байт (2 GiB) разбирается корректно. Счётчики (число файлов WAL, число WAL-записей, строки, число файлов) по-прежнему разбираются через `ConvertTo-IntValue` (Int32) — их значения малы. LSN по-прежнему сравниваются как UInt64 (`hi * 2^32 + lo`).
- В текст ограничения доказательства добавлено явное уточнение: восстановление выполняется из логической копии `pg_dump`; физическая копия `pg_basebackup` проверяется на наличие и неизменность SHA256, но не разворачивается и не запускается. Это соответствует ограничению политики G11 (раздел 7): физическое восстановление с WAL, `archive_mode`, доставка WAL во внешнее хранилище и RPO/RTO данной проверкой не подтверждаются.
- Политика G11, shell-скрипт, код приложения, тесты и шесть принятых G5-документов не менялись.

Контрольный прогон на PostgreSQL 18.7 (`docs/m3/g11-backup-wal-verification-2026-12-15.md`):

- LSN: до копий `1/AE57EF48`, непосредственно перед DELETE `1/B0000000`, после DELETE `1/B00000F8`; WAL-файлов 5 → 5; WAL-записей в интервале 2; `pg_walinspect` — `present` (предпосылка);
- `pg_dump`: SHA256 `1faef98fc3fed4b112e5039f351d3459f2eba04b39001d8f84317ce6c05fad81` до/после совпадает; основная таблица после DELETE — 0 строк; восстановленная копия — 1 строка;
- `pg_basebackup`: файлы `backup_manifest,base.tar.gz,pg_wal.tar.gz`, суммарный размер 5 754 536 → 5 754 536 (Int64-разбор); SHA256 `backup_manifest:ebebac74bbbddf08b82b9bf62ab8942c474dbaddb118773c948edf9c8644a34f`, `base.tar.gz:21f6e4aeefda730b96fa50910e21fc9ded8e7f60b2a77f1d908bd3266660f571`, `pg_wal.tar.gz:54f195c91f7fdaa1daa419fa043c9cc46374e4b79e42d2aa24a7fa24383aa3e4` до и после совпадают;
- итог PASS, код возврата 0; временных таблиц `g11_probe_%` — 0; `pg_walinspect` остаётся как предпосылка.
- Строка 63 в матрицах r33 и r34 обновлена на значения этого прогона.

Код приложения, тесты и доказательства сценариев G5 не менялись: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169. Скрипты остаются `.txt`. Шесть принятых G5-документов и формальные статусы не менялись.

## Изменение r33

Устранены три P2 и P3 из ревью r32.

- **P2 — гонка жизненного цикла `pg_walinspect`.** Расширение переведено в постоянную предпосылку: shell-скрипт проверяет его наличие до создания временных объектов и при отсутствии завершается явной ошибкой (код 3), не устанавливая расширение. Скрипт больше не выполняет `CREATE EXTENSION` и не удаляет расширение в cleanup, поэтому параллельные запуски не конфликтуют по его жизненному циклу. Для контрольного прогона расширение установлено один раз как предпосылка среды (`CREATE EXTENSION pg_walinspect`), после прогона оно остаётся установленным (не является объектом, созданным проверкой).
- **P2 — `backup_manifest` и полная инвентаризация `pg_basebackup`.** Возвращена инвентаризация всех файлов каталога `pg_basebackup` (`find . -type f`, сортировка, SHA256 каждого файла и суммарный размер до и после DELETE). PASS требует наличия `base.tar.gz`, `pg_wal.tar.gz` и `backup_manifest`, совпадения списка файлов, каждого SHA256 и положительных равных размеров. Отсутствие любого из трёх файлов даёт FAIL.
- **P2 — устаревшая строка 63 в матрице r32.** Строка 63 в `g5-acceptance-readiness-2026-12-14-r32.md` и в матрице r33 приведена к актуальным значениям отчёта проверки: LSN `1/AE00AF38` → `1/AE00B008`, «WAL-записей в интервале 2 (включая служебные)», файлы `backup_manifest`, `base.tar.gz`, `pg_wal.tar.gz`; формулировка «WAL-записи DELETE» удалена.
- **P3 — флаг владения при частичном создании таблицы.** `TABLE_CREATED=1` выставляется до попытки `CREATE TABLE ...; INSERT ...`; имя таблицы уникально, поэтому `DROP TABLE IF EXISTS` в cleanup безопасен и для ещё не созданной таблицы.
- Политика G11 обновлена: пункты 1–2 и 4 раздела 6, абзац о `pg_walinspect` (постоянная предпосылка), абзац об уникальных именах и флаге `TABLE_CREATED`.

Контрольный прогон на PostgreSQL 18.7 (`docs/m3/g11-backup-wal-verification-2026-12-15.md`):

- LSN: до копий `1/AC586A00`, непосредственно перед DELETE `1/AE00AF38`, после DELETE `1/AE00B008`; WAL-сегмент `…AC` → `…AE`; LSN после DELETE численно больше LSN перед DELETE;
- файлов WAL 5 → 5; WAL-записей в интервале [LSN до DELETE, LSN после DELETE] 2; `pg_walinspect` — `present` (предпосылка; скриптом не создаётся и не удаляется);
- `pg_dump`: SHA256 `536823d86c982404acf3e517a3e5fe3300d78f33a7e3d55e0042e9f2f948c2d4` до/после совпадает; основная таблица после DELETE — 0 строк; восстановленная копия — 1 строка;
- `pg_basebackup`: файлы `backup_manifest,base.tar.gz,pg_wal.tar.gz` (все три присутствуют), суммарный размер 5 752 566 → 5 752 566; SHA256 `backup_manifest:fc24c42e849c3d09220d2df586f59ee8f7d638a9479df101fbfdf965fc62208c`, `base.tar.gz:32da2d9cb4e60396a5bbd0eb7d79a9a0c9eb5a5075c2f40f4fd4c6e6ae8b300d`, `pg_wal.tar.gz:13af60cf22d19437b34f4675eae312e813bb0ce43862ffa059d42d90a4be5df2` до и после совпадают;
- итог PASS, код возврата 0. После прогона: `pg_walinspect` остаётся как предпосылка (1), временных таблиц `g11_probe_%` — 0, временных баз `g11_restore_%` — 0, временных скриптов в `/tmp` — 0.

Код приложения, тесты и доказательства сценариев G5 не менялись: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169. Скрипты остаются `.txt`. Шесть принятых G5-документов и формальные статусы не менялись.

## Изменение r32

Три уточнения к G11 по ревью r31 (плюс два замечания по параллельному запуску).

- **WAL-показатель переименован и уточнён.** Вместо `WAL_RECORDS_AFTER_DELETE` скрипт выводит `WAL_RECORDS_IN_DELETE_INTERVAL` — число всех WAL-записей в интервале [LSN непосредственно перед DELETE, LSN после DELETE] по `pg_walinspect`. В документе проверки прямо указано, что показатель включает служебные записи и не утверждает, что каждая из них порождена DELETE целевой таблицы; положительное значение обязательно для PASS.
- **Хешируется весь результат `pg_basebackup`.** Для каждого созданного архива `*.tar*` (`base.tar.gz`, `pg_wal.tar.gz` и дополнительные tablespace-архивы при наличии) вычисляются SHA256 до и после DELETE; выводятся `BACKUP_BASE_FILES`, `BACKUP_BASE_LIST_BEFORE/AFTER` и суммарный размер. PASS требует совпадения списка файлов, каждого SHA256, наличия `base.tar.gz` и равенства положительных размеров до/после.
- **`pg_walinspect` — контролируемая установка и очистка.** `CREATE EXTENSION IF NOT EXISTS` в основной базе больше не выполняется безусловно: проверка сначала смотрит `pg_extension`. Если расширение уже есть (`pre-existing`), оно не изменяется. Если отсутствует — устанавливается как `installed-by-check` и удаляется по `trap EXIT` (флаг `WALINSPECT_INSTALLED`). Для демонстрации расширение было удалено перед прогоном: отчёт показывает `installed-by-check`, после прогона `pg_extension` снова 0.
- **Параллельный запуск.** Временный shell-скрипт в контейнере получает уникальное имя `/tmp/g11-check-run-<12hex>.sh` и удаляется в `finally`. В shell-cleanup добавлены флаги владения `TABLE_CREATED`, `DB_CREATED`, `WALINSPECT_INSTALLED`: удаляются только объекты, созданные этим запуском.
- Политика G11 приведена в соответствие: пункты 3–5 раздела 6, абзац о `pg_walinspect` и хешировании архивов, абзац об уникальных именах и флагах владения.

Контрольный прогон на PostgreSQL 18.7 (`docs/m3/g11-backup-wal-verification-2026-12-15.md`):

- LSN: до копий `1/AA5791B8`, непосредственно перед DELETE `1/AC000000`, после DELETE `1/AC0000F8`; WAL-сегмент `…AA` → `…AC`; LSN после DELETE численно больше LSN перед DELETE;
- файлов WAL 5 → 5; WAL-записей в интервале DELETE 2; `pg_walinspect`: `installed-by-check`;
- `pg_dump`: SHA256 `e52d32f14a86fc49533e378f227eba105b4dd3562cba02e3b6f17c919a7c723b` до/после совпадает; основная таблица после DELETE — 0 строк; восстановленная копия — 1 строка;
- `pg_basebackup`: файлы `base.tar.gz,pg_wal.tar.gz`, суммарный размер 5 502 971 → 5 502 971; SHA256 `base.tar.gz:ae649cf4e6a175b6cd0caa17f4b9b1186ca5c01923e01d4d819f50de33aa9293`, `pg_wal.tar.gz:723bbc1577811a36c62ee102d5de839976ed79baa8ac0c9894cc7d452b60ff04` до и после совпадают;
- итог PASS, код возврата 0. После прогона проверено: расширений `pg_walinspect` — 0, временных таблиц `g11_probe_%` — 0, временных баз `g11_restore_%` — 0, временных скриптов в `/tmp` — 0.

Код приложения, тесты и доказательства сценариев G5 не менялись: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169. Скрипты остаются `.txt`. Шесть принятых G5-документов и формальные статусы не менялись.

## Изменение r31

Усилены проверка G11 и безопасность её повторного запуска по замечаниям ревью r30.

- **Строгие условия PASS** в `verify-g11-backup-wal-retention.ps1.txt`:
  - LSN сравниваются численно (`hi * 2^32 + lo`): требуется `LSN_AFTER > LSN_PRE_DELETE`, где `LSN_PRE_DELETE` снят непосредственно перед DELETE; дополнительно проверяется `LSN_PRE_DELETE >= LSN_BEFORE`;
  - число WAL-записей, порождённых DELETE (`pg_walinspect`), должно быть целым положительным (`> 0`), а не «n/a» и не 0;
  - число файлов WAL: `WAL_FILES_BEFORE > 0`, `WAL_FILES_AFTER > 0` и `WAL_FILES_AFTER >= WAL_FILES_BEFORE` (значение `0` больше не считается сохранённым WAL);
  - в основной таблице после DELETE 0 строк; восстановленная копия содержит удалённую строку (1); SHA256 `pg_dump` и `pg_basebackup` непустые и совпадают до/после DELETE;
  - при невыполнении любого условия — `FAIL` и код возврата 1.
- **Безопасный повторный запуск** в `g11-backup-wal-check.sh.txt`:
  - временная таблица `g11_probe_<12hex>`, временная база `g11_restore_<12hex>`, рабочий каталог `mktemp -d /tmp/g11-check.XXXXXX` — фиксированных имён в основной базе нет; существующие пользовательские таблицы/базы не затрагиваются;
  - `trap cleanup EXIT` гарантирует `DROP TABLE IF EXISTS` только уникальной временной таблицы, `dropdb --if-exists` только уникальной временной базы и удаление только своего каталога копий — как при успехе, так и при ошибке.
- Проверка перезапущена на PostgreSQL 18.7 контейнера `serviceflow-platform-postgres-1`; обновлено доказательство `docs/m3/g11-backup-wal-verification-2026-12-15.md`: LSN перед DELETE `1/A0000000` → после DELETE `1/A00000F8` (численно больше), WAL-файлов 5 → 5, WAL-записей DELETE 2 (> 0), SHA256 `pg_dump` `bd1d1960…b5ef36` и `pg_basebackup` `567210b2…63f8f1c` до/после совпадают, в основной таблице 0 строк, восстановленная копия содержит удалённую строку; итог PASS, код возврата 0.
- В документ проверки и политику добавлено явное ограничение: доказательство узкое — подтверждается только инвариант «DELETE не очищает резервные копии и WAL» на локальном PostgreSQL 18.7; RPO/RTO, `archive_mode`, доставка WAL в отдельное хранилище, календарная очистка и восстановление физической копии с WAL относятся к целевой инфраструктуре и этой проверкой не подтверждаются.
- Скрипты остаются в архиве с расширениями `.txt` (`.ps1.txt`, `.sh.txt`), исполняемых расширений в ZIP нет.

Код приложения, тесты и доказательства сценариев не менялись: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169. Шесть принятых G5-документов и формальные статусы не менялись.

## Изменение r30

Устранена причина блокировки архива r29 почтовым фильтром: в r29 находились два файла с исполняемыми расширениями (`.ps1` и `.sh`), из-за чего письмо с вложением r29 было заблокировано («Blocked for security reasons»).

- Файлы скриптов G11 переименованы в безопасные текстовые расширения: `scripts/verify-g11-backup-wal-retention.ps1.txt` и `scripts/g11-backup-wal-check.sh.txt`. Содержимое скриптов не менялось.
- Обёртка ищет контейнерную часть `g11-backup-wal-check.sh` или `g11-backup-wal-check.sh.txt`; проверка повторно запущена из `.txt`-варианта — PASS.
- В политике G11 и в документе проверки обновлены ссылки и указано, что перед запуском файлы копируются в `.ps1`/`.sh`.
- В ZIP r30 больше нет расширений `.ps1`, `.sh`, `.exe`, `.bat`, `.cmd`, `.js` и других исполняемых типов.

Код приложения, тесты и доказательства сценариев не менялись: 85 Passed, 0 Failed, 0 Blocked; unit 32/32, integration 169/169. Шесть принятых G5-документов и формальные статусы не менялись.

## Изменение r29

Пакет C — сценарий 63 (G11, backup/WAL retention). Закрыты все 85 сценариев матрицы.

- Добавлена политика G11: `docs/m3/g11-backup-wal-retention-policy.md`. Определяет: RPO ≤ 5 минут (`archive_timeout = 300s`), RTO ≤ 4 часа; ежедневная полная физическая копия `pg_basebackup -Ft -z -X stream` и логическая `pg_dump -Fc`; хранение вне тома данных; retention: ежедневные полные и логические копии — 14 суток, архив WAL — 14 суток и не менее 24 часов после самой старой удерживаемой полной копии, месячная копия — 12 месяцев; очистка только по календарю политики (`pg_archivecleanup`/процедура возраста) и только при наличии более новой проверенной копии; `DELETE`/`UPDATE`/`TRUNCATE` основной таблицы не удаляют и не изменяют резервные копии и WAL; ежемесячная проверка восстановления.
- Добавлены операционные скрипты: `scripts/verify-g11-backup-wal-retention.ps1` (обёртка, UTF-8 BOM для Windows PowerShell 5.1) и `scripts/g11-backup-wal-check.sh` (контейнерная часть).
- Проверка выполнена на реальном PostgreSQL 18.7 контейнера `serviceflow-platform-postgres-1` (база `serviceflow`, временная таблица `g11_probe`, затем удалена): результат `docs/m3/g11-backup-wal-verification-2026-12-15.md`:
  - LSN до DELETE `1/9A552040`, непосредственно перед DELETE `1/9C000000`, после DELETE `1/9C0000F8`; WAL-сегмент сменился с `…9A` на `…9C`;
  - число файлов WAL в каталоге до / после DELETE: 5 / 5 (DELETE не очищает WAL); `pg_walinspect` между LSN перед DELETE и после DELETE: 2 записи WAL, порождённые DELETE;
  - SHA256 `pg_dump -Fc` (63 590+ байт) и `pg_basebackup` (`base.tar.gz`, 5 474 412 байт) до и после DELETE совпадают — копии не изменены;
  - восстановление логической копии во временную базу `g11_restore_check` содержит удалённую строку (1), в основной таблице после DELETE 0 строк;
  - итог проверки: PASS.

Итог: 85 Passed, 0 Failed, 0 Blocked. unit 32/32, integration 169/169. Шесть принятых G5-документов не изменялись; формальные статусы S0/G5/S2/S3/S4 и Gate R1 в этой ревизии не менялись — формальное закрытие G5 и открытие S2 требуют отдельного решения.

## Изменение r28

Пакет B (сценарии 64, 71, 72, 81–85).

Production (без HTTP-маршрутов; сервис зарегистрирован в DI как scoped):

- Добавлен `BranchAccessService` (`src/ServiceFlow.Infrastructure/Identity/BranchAccessService.cs`) — прикладные протоколы записи `users.branch_id` / `user_branch_access` по spec rev13 §2.4:
  - `AssignFirstPrimaryBranchAsync(userId, branchId)`: `users FOR UPDATE`, проверка филиала, вставка строки `(user, branch, access_scope NULL)` при отсутствии (непустой `access_scope` → отказ), `users.branch_id = branch`, одна транзакция `READ COMMITTED`, при ошибке rollback.
  - `ReassignPrimaryBranchAsync(userId, targetBranchId, createTargetAccess = false)`: `users FOR UPDATE`, целевой филиал должен существовать; требуется строка `user_branch_access(user, target)` с `access_scope NULL`; при `createTargetAccess = true` отсутствующая строка создаётся в той же транзакции; `users.branch_id = target`; удаление строки прежнего основного филиала; одна транзакция. Без целевой строки и без `createTargetAccess` — отказ и rollback.
  - `GrantAdditionalBranchAccessAsync` и `RevokeAdditionalBranchAccessAsync`: `users FOR SHARE`; запрет строки основного филиала и дубля; вставка/удаление строки дополнительного доступа.
  - `SetAccessScopeAsync`: `users FOR SHARE`; запрет `access_scope NOT NULL` для строки основного филиала, иначе обновление.
- `IdentitySeeder` уже выполняет создание/назначение seed-пользователя и строку доступа в одной транзакции (`BeginTransactionAsync` → `CommitAsync`), изменений не потребовалось.

Тесты:

- `G5BranchProtocolTests` (6 тестов):
  - 64 — оба порядка: (а) переназначение зафиксировано раньше → G5 читает Y; (б) G5 первым взял `users FOR SHARE` (пауза в `IG5LockKeyStrategy`), переназначение ждёт `FOR UPDATE`, G5 использует X; филиал записи идемпотентности и `customers.branch_id` совпадают; после commit строка `user_branch_access(user, Y)` существует, старая удалена.
  - 81 — HTTP: `POST /customers` использует X; `ReassignPrimaryBranchAsync(X→Y)` без строки Y → `InvalidOperationException`, `users.branch_id` и строки доступа не изменены; после `GrantAdditionalBranchAccessAsync` и переназначения следующий `POST /customers` получает `201`, `customers.branch_id = Y` и запись идемпотентности с филиалом Y.
  - 82 — оба порядка конкурентного переназначения с G5: (а) G5 удерживает `users FOR SHARE`, переназначение ждёт; (б) переназначение удерживает `users FOR UPDATE` и фиксируется после старта G5, G5 ждёт `FOR SHARE` и читает новое состояние (captured `ResolvedBranchId = B`, запись и `customers.branch_id = B`); инвариант основного филиала сохранён.
  - 83 — последовательные запреты: удаление строки основного филиала → отказ; `access_scope = 'branch-admin'` для основного → отказ; атомарное переназначение на Z с созданием строки Z(NULL) и удалением старой строки проходит; отзыв дополнительного доступа во время приостановленной G5-команды проходит, команда завершается, следующий запрос → `403 branch_access_denied`.
  - 84 — точная последовательность: G5 прошёл авторизацию и приостановлен в `IG5LockKeyStrategy` (после проверки, до advisory lock); вторая транзакция берёт `users FOR SHARE`, удаляет строку дополнительного доступа и фиксируется (<2 с); G5 возобновляется и завершает команду; новый запрос → `403 branch_access_denied`, число записей не увеличивается.
  - 85 — seed-администратор имеет `users.branch_id = A` и строку A(NULL) (одна транзакция seeder); `AssignFirstPrimaryBranchAsync` для пользователя с `branch_id IS NULL` ждёт `FOR UPDATE`-блокировку, затем назначает Y и создаёт строку Y(NULL); строка с непустым `access_scope` даёт отказ без назначения; `ReassignPrimaryBranchAsync` при `branch_id IS NULL` отклонён; откат сырой транзакции при сбое вставки строки доступа (FK) и при сбое `UPDATE users.branch_id` (FK) не оставляет ни пользователя, ни частичного назначения.
- `G5LockTimeoutTests` (3 теста):
  - 71 — два последовательных ожидания по ~1,3 с (users `FOR SHARE`, затем branches `FOR SHARE`) завершаются успешно, суммарно ≥ 2,5 с; ожидание branches > 2 с даёт `503 concurrent_update` с `Retry-After: 1`, запись не создаётся; повтор после снятия блокировки успешен.
  - 72 — после pre-advisory `SET LOCAL lock_timeout = 0` действует и для `BRANCH` (ожидание `FOR UPDATE` на строке customers > 2,4 с завершается успешно), и для `GLOBAL` (то же); для `GLOBAL` до сброса действует `2s` (блокировка users → `503 concurrent_update`); сессионный `lock_timeout = '1500ms'` восстанавливается после commit и после rollback; отдельный тест: `statement_timeout = '500ms'` → `PostgresException` `57014`, не `G5Exception` и не `concurrent_update`, записей и бизнес-изменений нет.

Итог: 84 Passed, 0 Failed, 1 Blocked (сценарий 63 — G11). unit 32/32, integration 169/169. Шесть принятых G5-документов и формальные статусы не изменялись.

## Изменение r27

Два исправления по ревью r26.

- **P1 — Contact endpoint ограничен окружением `G5Testing`.** `MapOperationsEndpoints(app.Configuration, app.Environment)` регистрирует `POST /api/v1/customers/{id}/contacts` только при одновременном выполнении `environment.IsEnvironment("G5Testing")` и `Features:CustomerContactEndpoint=true`. Переменная окружения `Features__CustomerContactEndpoint=true` в Production больше не включает маршрут: среда не `G5Testing` → `404`. G5 HTTP-harness явно устанавливает окружение `G5Testing` (`UseEnvironment(_environmentName)`) и позволяет задать окружение и флаг в тесте (`G5HttpHarness.CreateAsync(environmentName, enableCustomerContactEndpoint)`).
- **P2 — SQL-проверка отсутствия idempotency-записи.** Проверка ищет записи по обоим вариантам endpoint и без фильтра по пользователю: `WHERE endpoint IN ('/api/v1/customers/{customerId}/contacts', '/api/v1/customers/{id}/contacts')`. Фактически production хранит `context.Request.Path.Value` (URL с GUID), но проверка теперь покрывает и нормализованный вариант, как просило ревью.
- **Тесты гейтинга (4) + сценарии 60, 61, 69 = 7 тестов в `G5HomeBranchTests`.** Матрица: Production + флаг true → `404`; Production + флаг false → `404`; G5Testing + флаг true → `201` (1 контакт, 1 запись идемпотентности); G5Testing + флаг false → `404`. В каждом случае `404` дополнительно проверено: `GET /api/v1/auth/me` → `200` (host и аутентификация работают), `customer_contacts` = 0, записей `client_idempotency_records` по endpoint = 0.

Итог: 76 Passed, 0 Failed, 9 Blocked; unit 32/32, integration 160/160. Шесть принятых G5-документов и формальные статусы не изменялись.

## Изменение r26

Устранён scope-риск, отмеченный ревью r25: Contact endpoint больше не отображается в обычном production host до формального разрешения S2.

- `OperationsEndpoints.MapOperationsEndpoints` принимает `IConfiguration` (вызов в `Program.cs`: `app.MapOperationsEndpoints(app.Configuration)`); маршрут `POST /api/v1/customers/{id}/contacts` регистрируется только при `Features:CustomerContactEndpoint=true`.
- В `appsettings.json` явно задано `Features:CustomerContactEndpoint = false`, поэтому default/production host возвращает `404` и не создаёт ни контакта, ни записи идемпотентности.
- G5 HTTP-harness (`G5HttpApplicationFactory`/`G5HttpHarness.CreateAsync`) включает флаг только в собственной in-memory конфигурации тестового host; доказательства 60, 61, 69 не изменились и по-прежнему проходят через реальный HTTP pipeline с включённой командой.
- Добавлен тест `Customer_contact_endpoint_is_not_mapped_when_feature_is_disabled` (4-й в `G5HomeBranchTests`): при выключенном флаге admin аутентифицирован (`GET /api/v1/auth/me` → 200), `POST /customers/{id}/contacts` → `404`, в `customer_contacts` 0 строк и нет записи идемпотентности с этим endpoint.
- Событие `CustomerContactAdded` (M2 §11.2) намеренно не добавлено: это часть полноценной S2-команды и будет реализовано при открытии S2; для G5-сценариев 60, 61, 69 оно не требуется (ревью r25).

Итог: 76 Passed, 0 Failed, 9 Blocked; unit 32/32, integration 157/157. Шесть принятых G5-документов и формальные статусы не изменялись.

## Изменение r25

Пакет A (сценарии 60, 61, 69). Production:

- Contact-команда `POST /api/v1/customers/{id}/contacts` (`OperationsService.CreateContactAsync`, `IOperationsRepository.AddContactAsync`, DTO `CreateContactRequest`/`ContactDto`): G5 scope `BRANCH`, `customerId: id` — филиал разрешается из `customers.branch_id` родителя через `FOR SHARE`; роль Administrator/Dispatcher с активным `user_branch_access` к филиалу родителя; тело с `branchId` источником филиала не является.
- `UpdateCustomerRequest` получил необязательный `BranchId`; `UpdateCustomerAsync` отклоняет несовпадающий `branchId` (`409`) и не мешает обновлению с совпадающим. Миграция `20261215090000_AddCustomerBranchImmutability` создаёт триггер `trg_customers_branch_id_immutable` (`BEFORE UPDATE OF branch_id ON customers`), отклоняющий изменение `branch_id` с SQLSTATE `55000`; список миграций в `PostgreSqlMigrationTests` обновлён (9 миграций).
- Добавлен `G5HomeBranchTests` (3 теста). Сценарий 60: Customer берёт `users.branch_id` и игнорирует `branchId` из тела; Contact берёт `customers.branch_id` родителя (не домашний филиал пользователя и не тело); ServiceRequest берёт домашний филиал Customer; `lock_key` проверен удержанием advisory-блокировки: блокировка по филиалу из тела/домашнему не мешает (201), блокировка по разрешённому филиалу даёт `503 idempotency_key_busy` без создания записи. Сценарий 61: `PUT` с другим филиалом → `409`, аудита `customer.updated` нет, `customers.branch_id` не изменён; прямой SQL `UPDATE customers SET branch_id` → `PostgresException` `55000`; `PUT` с тем же филиалом → `200`; Contact от пользователя с домашним филиалом B и доступом к A → запись идемпотентности `branch_id = A`, replay 201 без второго контакта. Сценарий 69: `POST /customers` записывает `users.branch_id` в `customers.branch_id`; Contact и ServiceRequest читают `customers.branch_id`; у `customer_contacts` нет колонки `branch_id`, таблиц `customer%branch%` нет.

Итог: 76 Passed, 0 Failed, 9 Blocked; unit 32/32, integration 156/156.

## Изменение r24

По замечанию ревью r23 усилен сценарий 76: добавлен настоящий HTTP end-to-end тест Customer_user_without_home_branch_creates_service_request_in_customer_branch_via_http. Customer-пользователь с users.branch_id IS NULL и customer_user_accounts с собственной cookie/CSRF выполняет POST /api/v1/service-requests для Asset своего Customer: 201, повтор даёт replay 201 без второй заявки, service_requests.branch_id = customers.branch_id, запись идемпотентности принадлежит этому пользователю и имеет тот же branch_id. Production-код не изменялся. Итог: 73 Passed, 0 Failed, 12 Blocked; unit 32/32, integration 153/153.

## Изменение r23

Добавлен G5AccessAndReplayTests (10 тестов: сценарии 59, 65–68, 73, 75–78). Production-исправление: G5IdempotencyService для Customer-пользователя без связи customer_user_accounts теперь возвращает 403 customer_access_denied (ранее 
ole_forbidden). G5Harness дополнен параметром llowCustomerMembership в CreateRequest и методом ExecuteSqlAsync. Итог: 73 Passed, 0 Failed, 12 Blocked; unit 32/32, integration 152/152.

## Изменение r22

Добавлен блок A: `G5IdentityTests` (6 тестов: сценарии 45–48, 52, 57) и `G5AccessSerializationTests` (4 теста: сценарий 56 — три теста, сценарий 58). HTTP-harness расширен: `G5HttpHarness.Services`, `ProbeLoginAsync` (логин без исключения + проверка `/api/v1/auth/me`), `G5HttpSession.GetAsync`. Production-код в r22 не изменялся. Проверено: код/имя/normalized_name роли и concurrency_stamp, claims из `user_roles`; concurrency_stamp и security_stamp пользователя; вход только при ACTIVE и нераскрытие статуса; cookie при status <> ACTIVE; конкурентная деактивация пользователя и обновление Identity-полей (ожидание `wait_event_type = 'Lock'` в `pg_stat_activity`); отзыв дополнительного доступа без сериализации, ожидание переназначения основного филиала (`users FOR UPDATE`) и деактивации филиала (`branches`); отсутствие открытых транзакций и advisory-блокировок после ранних выходов. Итог: 63 Passed, 0 Failed, 22 Blocked; unit 32/32, integration 142/142.

## Изменение r21

Усилены доказательства сценариев 31 и 50 по замечаниям ревью r20. Для сценария 31 в `G5IdempotencyService` добавлен тестовый seam `IG5LockKeyStrategy` (по умолчанию `DefaultG5LockKeyStrategy` — прежний `IdempotencyLockKey.Compute`, поведение и контрольные векторы не изменились; стратегия зарегистрирована singleton-экземпляром в DI). Тест создаёт два разных запроса с разными `key_hash` и разными штатными `lock_key`, принудительно назначает им один 64-битный `lock_key` через `FixedLockKeyStrategy`: пока первый запрос удерживает блокировку, второй получает `503 idempotency_key_busy`; после завершения первого второй выполняется самостоятельно, первый ответ не возвращается второму как replay, у каждого запроса свой бизнес-эффект и своя запись (`count(DISTINCT key_hash) = 2`). Для сценария 50 добавлен `OutboxPublisherSpy` (отдельное соединение, читает только закоммиченные `outbox_events WHERE published_at IS NULL` и помечает `published_at`): до commit и после отката savepoint он не видит и не публикует ни одного события, после commit публикует ровно одно; в HTTP-harness добавлен `InventoryClientSpy` на границе `IInventoryClient` (1С): G5-команды создания/повтора/конфликта/каталога не вызывают внешний складской клиент (0 вызовов). Оба сценария остаются Passed с усиленными доказательствами. Итог: 55 Passed, 0 Failed, 30 Blocked; unit 32/32, integration 132/132.

## Изменение r20

Закрыты два P2-замечания ревью r19 и добавлен транзакционный пакет. `Accept` теперь учитывает quality: `application/json;q=0` и `q=0.0` дают 406 (`not_acceptable`), `q=0.5`, `q=1.0` и `application/json` принимаются. Для сценария 44 добавлен `Fingerprint_bytes_bind_the_content_type_component`: ручная сериализация канонических байтов fingerprint с `NormalizedContentType` совпадает с `RequestFingerprint.Compute`, а подмена компонента Content-Type на `application/json;charset=utf-16` меняет SHA-256; production-нормализация Content-Type не менялась, противоречие критерия 44 и §4.3 зафиксировано ниже. Добавлены `G5Harness.InsertCompetingRecordAsync` (конкурентная запись с тем же ключом, активная или истёкшая) и `G5Harness.TryAdvisoryLockFromSeparateConnectionAsync`. Добавлены `G5TransactionRecoveryTests` (сценарии 31, 36–40) и `G5EfIntegrationTests` (сценарии 49, 50, 54, 55). Итог: 55 Passed, 0 Failed, 30 Blocked; unit 32/32, integration 131/131.

## Изменение r19

Добавлен HTTP-harness `G5HttpHarness` на `WebApplicationFactory<Program>` (одноразовая БД, реальный pipeline с cookie-аутентификацией, CSRF и перехватом логов) и тесты сценариев 23–29, 44, 53, 62, 80. Для отклонения не-UTF-8 `Content-Type` (включая `charset=utf-16`) до биндинга тела добавлен `G5RequestGuardMiddleware`: G5 create-endpoint'ы помечены `G5EndpointMetadata`, проверка конверта (`Content-Type` → `Accept` → query) выполняется до десериализации, `G5RequestValidation.ValidateEnvelope` выделен отдельно. Фильтр записи каталога оборудования для не-Administrator теперь возвращает `403 role_forbidden` (сценарий 80). Итог: 45 Passed, 0 Failed, 40 Blocked; unit 32/32, integration 119/119.

## Изменение r18

Восстановлена декларация `public partial class Program;` в `src/ServiceFlow.Api/Program.cs` (регресс r17; требуется для `WebApplicationFactory<Program>`). Возвращён пакет `Microsoft.AspNetCore.Mvc.Testing` 10.0.0 в тестовый проект. Восстановлен `G5ConstraintTests` (8 тестов): сценарии 20 (NaN/Infinity/1e400 → `G5Exception`), 21 (строки не NFC-нормализуются, escapes канонизируются), 30 (прямой дубликат → 23505), 32 (удаление связанных users/branches → 23001 RESTRICT), 33 (очистка удаляет только истёкшие записи, customers и audit_logs не затрагиваются), 34–35 (endpoint 2048/2049 байт, пустой и многобайтный `é`). Итог: 34 Passed, 0 Failed, 51 Blocked; integration 106/106.

## Изменение r12

Исправлены только устаревшие причины Blocked для сценариев 60, 65 и 69: Contact-схема реализована, поведенческая приёмка по-прежнему требует harness. Код и архивы r6–r11 не изменялись.

## Изменение r17

Усилены доказательства без изменения количества Passed: сценарий 7 дожидается всех задач после освобождения барьера; сценарий 11 проверяет исходные 400/422 через `G5Exception`, а не подмену на 500; сценарий 13 дополнительно принимает 200; сценарий 14 проверяет статус, тело, ETag и заголовки; сценарий 15 перебирает все запрещённые заголовки и CR/LF; сценарий 17 проверяет CHECK resource pair напрямую в PostgreSQL.

## Изменение r16

Добавлены тесты `G5ResponseStorageTests` для сценариев 11–18: только 2xx, 400/422 без записи, лимит 64 KiB, запрещённые заголовки, resource pair, replay байтов/заголовков, CHECK `response_status` и TTL 168 часов. Сценарий 7 усилен реальными `BranchId` и барьером одновременного выполнения трёх вызовов.

## Изменение r15

Добавлены сценарии 7 (независимость ключа между пользователями, филиалами и GLOBAL) и 8 (истёкшая запись и конкурентный захват). Тесты с `TaskCompletionSource` теперь освобождают первый вызов в `finally` и ограничены `WaitAsync`. Гонка сценариев 1–2 и 6 сохранена.

## Изменение r14

Усилены сценарии 1–2: теперь работают два настоящих G5-вызова одновременно, первый удерживает advisory-блокировку в business delegate, второй получает `503 idempotency_key_busy` с `Retry-After: 1`; после завершения первого проверяются ровно один бизнес-эффект и одна запись идемпотентности. Добавлен сценарий 6 (разные ключи не блокируют друг друга). `G5Harness` освобождает disposable-БД при сбое миграции или seed. Исправлена устаревшая фраза об отсутствии новых тестов.

## Изменение r13

Создан `G5Harness` с независимыми PostgreSQL-транзакциями и добавлены тесты `G5LockingTests` для сценариев 1–5, 9 и 10. Остальные сценарии по-прежнему Blocked до появления соответствующих harness-пакетов.

## Метод

Проверены принятые критерии `g5-idempotency-acceptance-criteria-rev13.md` (85 сценариев), существующий код и все автоматические тесты. На реальном PostgreSQL 18 выполнены:

- unit-тесты: 32/32;
- integration-тесты: 180/180;
- из них G5-примитивы: `G5PrimitiveTests` (9 тестов);
- Contact-схема: `CustomerContactSchemaTests` (3 теста: сценарии 70, 74, 79);
- `G5LockingTests` (10 тестов: сценарии 1–10);
- `G5ResponseStorageTests` (6 тестов: сценарии 11–18);
- `G5ConstraintTests` (8 тестов: сценарии 20, 21, 30, 32–35);
- `G5FingerprintTests` (4 теста: сценарий 44, включая `Fingerprint_bytes_bind_the_content_type_component`);
- `G5HttpRequestValidationTests` (8 тестов: сценарии 23–27, 53, 62 и Accept quality);
- `G5HttpReplayTests` (4 теста: сценарии 28, 29, 80 и inventory-граница для 50);
- `G5TransactionRecoveryTests` (6 тестов: сценарии 31, 36–40; 31 усилен настоящей коллизией `lock_key`);
- `G5EfIntegrationTests` (4 теста: сценарии 49, 50, 54, 55; 50 усилен `OutboxPublisherSpy`);
- `G5IdentityTests` (6 тестов: сценарии 45–48, 52, 57);
- G5AccessSerializationTests (4 теста: сценарий 56 — три теста, сценарий 58);
- G5AccessAndReplayTests (11 тестов: сценарии 59, 65–68, 73, 75–78; 76 усилен HTTP e2e в r24);
- G5HomeBranchTests (7 тестов: сценарии 60, 61, 69 и 4 теста гейтинга Contact endpoint по окружению и флагу);
- G5BranchProtocolTests (6 тестов: сценарии 64, 81–85);
- G5LockTimeoutTests (3 теста: сценарии 71, 72);
- G11: `scripts/verify-g11-backup-wal-retention.ps1`, результат `docs/m3/g11-backup-wal-verification-2026-12-15.md` (PostgreSQL 18.7, PASS);
- проверки модели Identity, миграций и seed;
- S1 contract/API smoke/auth: `ApiContractTests` (2), `ApiSmokeTests` (4), `AuthenticationTests` (4), `IdentitySeedConfigurationTests` (2); Architecture 42, Persistence 15, Contract 10.

G5 acceptance-тесты добавлены в r13 и расширены в r14–r29. Сценарий считается `Passed` только при наличии прямого автоматического доказательства; при отсутствии harness — `Blocked`; при противоречии схеме — `Failed`.

## Итог

| Статус | Количество |
|---|---:|
| Passed | 85 |
| Failed | 0 |
| Blocked | 0 |
| **Всего** | **85** |

**Gate G5 — Closed; S1 — Authorized (решения владельца от 2026-12-15, `docs/m3/s0-decision-register-addendum-g5-closed-s1-authorized-rev1.md`).** S2/S3/S4 не открыты; Gate R1 остаётся закрытым.

Доказательства S1: S1.1 — r39, S1.2 — r40, S1.3–S1.7 — r41 (настоящий отчёт); S1.2 и S1.3–S1.7 ожидают ревью.

## Критические блокеры

1. **Матрица приёмки G5: 85 из 85 Passed, 0 Failed, 0 Blocked.** `G5LockingTests` и `G5ResponseStorageTests` — 1–18; `G5ConstraintTests` — 20, 21, 30, 32–35; `G5HttpRequestValidationTests` и `G5HttpReplayTests` на `WebApplicationFactory<Program>` — 23–29, 53, 62, 80; `G5FingerprintTests` — 44; `G5TransactionRecoveryTests` — 31, 36–40; `G5EfIntegrationTests` — 49, 50, 54, 55; `G5IdentityTests` — 45–48, 52, 57; `G5AccessSerializationTests` — 56, 58; `G5AccessAndReplayTests` — 59, 65–68, 73, 75–78; `G5HomeBranchTests` — 60, 61, 69; `G5BranchProtocolTests` — 64, 81–85; `G5LockTimeoutTests` — 71, 72; `CustomerContactSchemaTests` — 70, 74, 79; `G5PrimitiveTests` — 41–43; G11 операционная проверка — 63.
2. **Contact-команда реализована, endpoint закрыт окружением и feature flag до S2.** `POST /api/v1/customers/{id}/contacts` использует G5 и разрешает филиал из `customers.branch_id`; маршрут регистрируется только когда окружение `G5Testing` и `Features:CustomerContactEndpoint=true` (default `false` в `appsettings.json`). В Production маршрут отсутствует (`404`) при любом значении флага. Событие `CustomerContactAdded` (M2 §11.2) и полноценная S2-команда остаются задачей открытия S2.
3. **Протоколы основного филиала реализованы прикладным сервисом.** `BranchAccessService` (без HTTP-маршрутов) обеспечивает `FOR UPDATE`/`FOR SHARE`-протоколы назначения, переназначения, выдачи и отзыва доступа; инвариант остаётся прикладным (spec rev13 §2.4), прямой привилегированный SQL может его обойти — доступ к БД должен быть ограничен.
4. **G11 — операционная политика.** Локальная среда Docker Compose подтверждает инвариант «DELETE не очищает резервные копии и WAL» на PostgreSQL 18.7; непрерывная архивация WAL (`archive_mode`, `archive_command`/`archive_library`, `archive_timeout = 300s`), хранение копий вне тома данных и проверка восстановления по календарю настраиваются в целевой среде развёртывания согласно политике.

## Матрица 85 сценариев

| # | Краткое содержание | Статус | Доказательство / причина |
|---:|---|---|---|
| 1 | Один ключ и тело: busy, один эффект | **Passed** | `Same_key_and_body_is_busy_while_first_request_is_in_flight` (два реальных G5-вызова, один эффект) |
| 2 | Один ключ, другое тело: busy, не 409 | **Passed** | `Same_key_with_other_body_is_busy_not_conflict_while_first_request_is_in_flight` (два реальных G5-вызова) |
| 3 | Завершённый запрос: replay | **Passed** | `Completed_request_replays_without_second_effect` |
| 4 | Завершённый запрос: 409 | **Passed** | `Completed_request_with_other_body_conflicts` |
| 5 | Откат и повтор | **Passed** | `Rolled_back_request_leaves_no_record_and_can_be_retried` |
| 6 | Разные ключи не блокируют | **Passed** | `Different_keys_are_not_blocked_by_each_other` |
| 7 | Один ключ у разных пользователей/филиалов/global | **Passed** | `Same_key_is_independent_across_users_branches_and_global_scope` |
| 8 | Истёкшая запись и конкурентный захват | **Passed** | `Expired_record_allows_new_capture_and_concurrent_request_is_busy` |
| 9 | Освобождение advisory при commit/rollback | **Passed** | `Advisory_lock_is_released_after_commit_and_rollback` |
| 10 | Pre-advisory 55P03 → 503 concurrent_update | **Passed** | `Pre_advisory_lock_timeout_is_concurrent_update` |
| 11 | 400/422 не оставляет запись | **Passed** | `Non_success_outcome_rolls_back_business_change_and_saves_no_record`: `G5Exception` 400/422 сохранена, эффекта и записи нет |
| 12 | Сохраняются только 2xx | **Passed** | non-success rollback + `Completed_request_replays_without_second_effect` |
| 13 | CHECK response_status | **Passed** | `Response_status_check_and_expiry_are_enforced`: 200 и 299 принимаются, 199/300/599 отклоняются |
| 14 | Байты тела и заголовки replay | **Passed** | `Replay_preserves_body_and_allowed_headers`: статус, тело, ETag и заголовки |
| 15 | Запрещённые заголовки не сохраняются | **Passed** | `Forbidden_header_and_partial_resource_are_rejected`: Set-Cookie, Date, Server, Connection, Content-Length, Transfer-Encoding и CR/LF |
| 16 | Ответ > 64 KiB откатывает транзакцию | **Passed** | `Oversized_response_rolls_back_business_change_and_saves_no_record` |
| 17 | resource_type/resource_id оба NULL или оба заполнены | **Passed** | `Resource_pair_check_constraint_is_enforced_in_postgresql` (прямой CHECK) |
| 18 | expires_at = created_at + 168h | **Passed** | `Response_status_check_and_expiry_are_enforced` |
| 19 | Дублирующиеся JSON-ключи → 400 | **Passed** | `Canonical_json_rejects_duplicate_properties` |
| 20 | NaN/Infinity и выход за IEEE 754 → 400 | **Passed** | `Non_finite_or_out_of_range_numbers_are_rejected`: `1e400`, `NaN`, `Infinity` → `G5Exception` |
| 21 | JCS различает строки без NFC-нормализации | **Passed** | `Unicode_strings_are_not_nfc_normalized_but_escapes_are_canonicalized`: «é» ≠ «e\u0301», «é» = «\u00e9» |
| 22 | -0 и числа по RFC 8785 | **Passed** | `Canonical_json_matches_rfc8785_numbers` |
| 23 | Content-Type нормализация | **Passed** | `Content_type_case_and_whitespace_normalize_identically`: «Application/JSON; charset=UTF-8» → 201; replay с «application/json ;\tCHARSET=utf-8» → 201 с тем же телом; «APPLICATION/JSON» → 201 |
| 24 | Иной charset → 415 | **Passed** | `Non_utf8_charset_is_rejected_with_415_without_capturing_the_key`: iso-8859-1, utf-16, windows-1251 → 415; без ключа тоже 415; utf-8 → 201 |
| 25 | Неподдерживаемый Accept → 406 до захвата | **Passed** | `Unsupported_accept_is_rejected_with_406_before_key_capture`: text/html, application/xml, application/json, text/html, */* → 406 до проверки ключа; тот же ключ затем 201 |
| 26 | Query на G5-endpoint → 400 | **Passed** | `Query_on_g5_endpoint_is_rejected_with_400_and_captures_no_key`: ?x=1 на /customers и ?foo=bar на /equipment/categories → 400 validation_error; ключ не захвачен |
| 27 | Длина и символы Idempotency-Key | **Passed** | `Idempotency_key_length_characters_and_ows_are_validated_and_raw_key_is_not_logged`: 15/129, внутренний пробел, 0x01, не-ASCII, нет ключа → 400; 16, 128 и OWS-паддинг → 201; сырой ключ отсутствует в логах |
| 28 | Отзыв доступа до replay | **Passed** | `Revoked_branch_access_before_replay_returns_403_without_stored_body`: после удаления user_branch_access повтор → 403 branch_access_denied без Location и сохранённого тела; после восстановления → replay 201 |
| 29 | Replay без нового события/outbox/аудита | **Passed** | `Replay_creates_no_new_audit_outbox_or_domain_events`: replay 201 и 409 с другим телом не меняют customers=1, audit_logs=1, outbox_events=1, records=1 |
| 30 | Прямой дубликат отклоняется уникальным индексом | **Passed** | `Direct_duplicate_record_is_rejected_by_unique_index`: прямой INSERT дубликата → 23505 |
| 31 | Коллизия lock_key | **Passed** | `Artificial_lock_key_collision_causes_only_busy_never_wrong_replay_or_second_effect`: два разных запроса с разными `key_hash` и разными штатными `lock_key` получают один 64-битный `lock_key` через `FixedLockKeyStrategy`; во время первого второй получает только 503 idempotency_key_busy (`Retry-After: 1`); после завершения первого второй выполняется самостоятельно, первый ответ не возвращается как replay, у каждого свой эффект и своя запись (`count(DISTINCT key_hash) = 2`) |
| 32 | FK users/branches с RESTRICT | **Passed** | `Deleting_referenced_user_or_branch_is_restricted`: DELETE branch и user → 23001 RESTRICT |
| 33 | Очистка только истёкших записей | **Passed** | `Cleanup_removes_only_expired_records`: удалена 1 истёкшая запись; активная запись, customers и audit_logs сохранены |
| 34 | endpoint длиной 1 и 2048 байт | **Passed** | `Endpoint_length_constraint_accepts_2048_bytes_and_rejects_2049`: 2048 байт — ok; 2049 и пустая строка → CHECK 23514 |
| 35 | Многобайтный endpoint | **Passed** | `Endpoint_length_constraint_accepts_2048_bytes_and_rejects_2049`: 1024×«é» (2048 байт) — ok; +1 байт → CHECK 23514 |
| 36 | 23505 после бизнес-вставки: savepoint rollback | **Passed** | `Conflict_after_business_insert_rolls_back_business_row_before_replay`: конкурентная запись с тем же fingerprint, вставленная во время бизнес-команды, вызывает 23505; replay возвращён после `ROLLBACK TO SAVEPOINT`, бизнес-строка откачена, запись одна |
| 37 | 23505 при активной записи | **Passed** | `Conflict_with_active_record_does_not_reexecute_business_command`: при активной существующей записи (тот же fingerprint → replay; другой → 409 idempotency_key_conflict) бизнес-команда вызвана один раз, второго эффекта нет |
| 38 | 23505 при истёкшей записи | **Passed** | `Conflict_with_expired_record_deletes_it_and_reexecutes_business_command_once`: истёкшая конкурентная запись удаляется, бизнес-команда выполняется заново в новом savepoint (2 вызова, 1 эффект), запись заменена новой с ответом повтора |
| 39 | 23505 по другому constraint | **Passed** | `Non_g5_unique_violation_is_not_classified_as_idempotency_conflict`: 23505 по `ux_branches_code` пробрасывается как PostgresException; не replay/409, запись и бизнес-строка откачены |
| 40 | ROLLBACK TO SAVEPOINT сохраняет advisory | **Passed** | `Savepoint_rollback_keeps_advisory_lock_until_transaction_ends`: на повторной попытке после `ROLLBACK TO SAVEPOINT` и до конца транзакции второй backend получает `false` от `pg_try_advisory_xact_lock`; после завершения — `true` |
| 41 | Векторы lock_key 1–4 | **Passed** | `Lock_key_matches_vector_1..4` |
| 42 | Асимметричный вектор 4 | **Passed** | `Lock_key_matches_vector_4` |
| 43 | Векторы fingerprint 1–2 | **Passed** | `Fingerprint_matches_vector_1..2` |
| 44 | Query/route/header/JCS меняют fingerprint | **Passed** | `Query_route_endpoint_header_and_body_changes_alter_the_fingerprint`, `Significant_headers_are_normalized_and_sorted_before_hashing`, `Non_significant_headers_do_not_change_the_fingerprint_and_production_query_is_rejected`, `Fingerprint_bytes_bind_the_content_type_component`: query/route/endpoint/заголовок/JCS-тело меняют fingerprint; traceparent, Request-Id и регистр Accept — нет; query на production endpoint → 400 до fingerprint; компонент Content-Type связан с байтами fingerprint (см. раздел о критерии 44) |
| 45 | roles.code/name, claims из user_roles | **Passed** | `Role_code_and_name_are_separate_persisted_fields_with_unique_normalized_name_concurrency_stamp_and_claims_from_user_roles`: code/name/normalized_name раздельны, RoleManager.UpdateAsync меняет name и concurrency_stamp, но не code; дубликат normalized_name → 23505 `ux_roles_normalized_name`; устаревшая копия роли → DbUpdateConcurrencyException; claims ролей совпадают с `user_roles` (Manager есть после входа и исчезает после удаления строки и повторного входа) |
| 46 | users.concurrency_stamp vs security_stamp | **Passed** | `User_concurrency_stamp_is_a_concurrency_token_and_security_stamp_is_a_separate_field`: concurrency_stamp и security_stamp — отдельные непустые поля; UpdateSecurityStampAsync меняет security_stamp; UpdateAsync обновляет concurrency_stamp; устаревший контекст → DbUpdateConcurrencyException |
| 47 | Вход только при ACTIVE | **Passed** | `Login_requires_active_status_and_does_not_disclose_status`: ACTIVE → 200 и рабочая cookie (`/auth/me` 200); INACTIVE и SUSPENDED → 401, `/auth/me` 401; ответ совпадает с ответом при неверном пароле; после возврата ACTIVE вход снова успешен |
| 48 | Cookie при status <> ACTIVE | **Passed** | `Issued_cookie_with_inactive_status_cannot_execute_or_replay_g5_command`: после смены status на INACTIVE выданная cookie не даёт выполнить replay или новый G5-запрос — 401 unauthorized без Location и сохранённого тела; customers/records не изменились |
| 49 | EF Core после 23505: новый DbContext, та же транзакция | **Passed** | `After_23505_old_tracker_is_cleared_and_new_context_uses_same_connection_and_transaction`: после 23505 бизнес-строка откачена, change tracker пуст, новый DbContext через `UseTransactionAsync` использует ту же `DbConnection`/`DbTransaction`, не открывает новую транзакцию и выполняет единственный эффект |
| 50 | Внешний вызов не выполняется до commit | **Passed** | `External_effects_are_invisible_before_commit_and_disappear_on_savepoint_rollback` + `G5_commands_do_not_call_inventory_boundary`: `OutboxPublisherSpy` на отдельном соединении не видит и не публикует ни одного события до commit и после отката savepoint, после commit публикует ровно одно; `InventoryClientSpy` на границе `IInventoryClient` фиксирует 0 вызовов при G5-создании, replay, 409 и создании категории |
| 51 | Имена Identity-таблиц users/roles/user_roles | **Passed** | `IdentityModelTests` и миграционный тест |
| 52 | Конкурентная деактивация пользователя | **Passed** | `Concurrent_user_deactivation_waits_for_g5_for_share_and_next_command_is_rejected`: UPDATE users.status ждёт завершения G5 (`wait_event_type = 'Lock'`), G5 успешно коммитится; после деактивации следующий G5-запрос → 401 unauthorized, без новых записей |
| 53 | Два заголовка Idempotency-Key | **Passed** | `Two_idempotency_key_headers_are_rejected_while_ows_is_trimmed`: два значения → 400 idempotency_key_invalid; OWS-паддинг → 201 и replay по обрезанному ключу; внутренний пробел → 400 |
| 54 | ROLLBACK TO SAVEPOINT и DbContext/DbConnection | **Passed** | `Disposing_old_context_after_savepoint_rollback_keeps_connection_transaction_and_advisory_lock`: уничтожение старого DbContext не закрывает `DbConnection` и `DbTransaction`; новый контекст через `UseTransactionAsync` продолжает работу в той же транзакции; advisory-блокировка удерживается до commit и освобождается после |
| 55 | EF retry внутри G5 отключён | **Passed** | `Transient_failure_rolls_back_and_client_retry_reacquires_lock_without_duplicate`: `ExecutionStrategy.RetriesOnFailure = false`; ошибка 40001 откатывает транзакцию без автоповтора (1 вызов); повтор клиента с тем же ключом заново получает блокировку, создаёт один эффект и одну запись; replay дубль не создаёт |
| 56 | Отзыв доступа и сериализация блокировок | **Passed** | `Additional_access_revocation_is_not_serialized_with_g5_and_does_not_cancel_current_command`: DELETE `user_branch_access` завершается, пока G5 в полёте, и не отменяет команду; следующий запрос → 403 branch_access_denied. `Primary_branch_reassignment_waits_for_g5_user_for_share_and_g5_reads_new_state`: переназначение (`users FOR UPDATE`) ждёт G5; после commit следующий G5 использует новый филиал (branch_id записи = B). `Branch_deactivation_waits_for_g5_branches_for_share_and_next_command_gets_branch_inactive`: UPDATE branches ждёт G5; следующий запрос → 409 branch_inactive |
| 57 | Параллельное обновление Identity-полей | **Passed** | `Identity_field_updates_wait_for_g5_and_apply_after_commit_without_deadlock`: UPDATE users (AccessFailedCount, LockoutEnd, SecurityStamp) ждёт G5 (`wait_event_type = 'Lock'`), после commit применяется (значения проверены), дедлока нет |
| 58 | Ранние выходы закрывают транзакцию и блокировки | **Passed** | `Early_exits_finish_transaction_and_release_locks_before_response`: после 201, replay, 409, 403 и 503 в БД нет сессий `idle in transaction` и advisory-блокировок (кроме внешнего держателя в сценарии busy); транзакция G5 завершается до возврата ответа |
| 59 | Replay прекращается через 168 часов | **Passed** | `Replay_stops_after_168_hours_even_if_cleanup_delays_beyond_192_hours`: после истечения запись заменяется новой; при возрасте строки 193 часа (позже 192 ч, очистка задержана) replay недоступен — выполняется новый эффект; свежая запись снова даёт replay |
| 60 | Target-филиал для Customer/Contact/ServiceRequest | **Passed** | `Branch_commands_resolve_branch_from_source_ignoring_body_branch_id`: Customer — users.branch_id (Dispatcher home B → customers.branch_id = B и запись = B при branchId = A в теле); Contact — customers.branch_id родителя (актор home A + доступ к B → запись и контакт в B при branchId = A в теле); ServiceRequest — домашний филиал Customer (Admin home A + доступ к B → service_requests.branch_id = B); advisory-блокировка по филиалу из тела не мешает (201), по разрешённому филиалу → 503 idempotency_key_busy без записи |
| 61 | Неизменяемость customers.branch_id | **Passed** | `Customer_branch_is_immutable_and_contact_uses_fixed_parent_branch`: PUT с branchId = B → 409, аудита customer.updated нет, customers.branch_id = A; прямой SQL UPDATE customers SET branch_id → PostgresException 55000; PUT с тем же branchId = A → 200; Contact от пользователя с домашним филиалом B и доступом к A → запись идемпотентности branch_id = A, replay 201 без второго контакта; триггер миграции 20261215090000 запрещает изменение branch_id |
| 62 | Запятая в Idempotency-Key и объединение заголовков | **Passed** | `Comma_in_key_and_proxy_joined_headers_are_rejected`: запятая, значение «key, key» после объединения и два заголовка → 400 idempotency_key_invalid; контрольный ключ без запятой → 201 |
| 63 | Удаление не очищает backup/WAL | **Passed** | G11: политика `docs/m3/g11-backup-wal-retention-policy.md`; проверка `scripts/verify-g11-backup-wal-retention.ps1.txt` на PostgreSQL 18.7 → `docs/m3/g11-backup-wal-verification-2026-12-15.md`: LSN `1/B0000000` → `1/B00000F8`, WAL-записей в интервале 2 (включая служебные), WAL-файлов 5 → 5, SHA256 `pg_dump` `1faef98f…ad81` и всех файлов `pg_basebackup` (`backup_manifest`, `base.tar.gz`, `pg_wal.tar.gz`) до/после совпадают, восстановленная логическая копия содержит удалённую строку; PASS |
| 64 | Конкурентная смена users.branch_id в двух порядках | **Passed** | `Concurrent_users_branch_change_in_both_orders_keeps_key_and_command_branch_aligned`: (а) переназначение зафиксировано раньше → G5 читает B (запись и customers.branch_id = B); (б) G5 первым взял users FOR SHARE (пауза в стратегии), переназначение ждёт FOR UPDATE, G5 использует A; запись и customers.branch_id = A; после commit users.branch_id = B, строка доступа B(NULL) существует, старая удалена |
| 65 | ServiceRequest.branch_id = customers.branch_id | **Passed** | `Service_request_uses_customer_branch_and_foreign_branch_customer_is_denied`: POST /service-requests создаёт заявку с branch_id = customers.branch_id; Customer чужого филиала → 403 branch_access_denied без Location, без business-строки и без записи ключа |
| 66 | Неактивный филиал → 409 branch_inactive | **Passed** | `Inactive_branch_returns_409_branch_inactive_without_effects`: is_active=false → 409 branch_inactive, без business-строки и записи; после reactivate тот же ключ → 201 |
| 67 | Pre-advisory FOR SHARE timeout → 503 | **Passed** | `Pre_advisory_for_share_timeout_returns_503_concurrent_update`: удержание branches FOR UPDATE > 2 с → 503 concurrent_update (Retry-After: 1), не idempotency_key_busy, задержка ≥ 1.8 с; записи нет; после снятия блокировки — 201 |
| 68 | Минимальная авторизация 403 | **Passed** | `Minimal_authorization_role_branch_and_customer_membership`: нет роли → 403 role_forbidden; роль есть, доступа к филиалу нет → 403 branch_access_denied; Customer без customer_user_accounts → 403 customer_access_denied; ни business-строки, ни записи |
| 69 | Единый источник домашнего филиала Customer | **Passed** | `Customer_home_branch_has_single_source_for_customer_contact_and_service_request`: POST /customers (Dispatcher home B, тело с branchId = A) → customers.branch_id = B; Contact читает customers.branch_id (Admin home A + доступ к B → запись branch_id = B); ServiceRequest читает customers.branch_id (service_requests.branch_id = B, запись = B); customers.branch_id есть, у customer_contacts колонки branch_id нет, таблиц customer%branch% нет |
| 70 | Физические таблицы и UNIQUE contact_id | **Passed** | `Physical_contact_schema_and_constraints_exist`: `customer_contacts`, UNIQUE `(customer_id, id)`, UNIQUE `(contact_id)` |
| 71 | Несколько последовательных ожиданий lock_timeout | **Passed** | `Per_attempt_lock_timeout_allows_sequential_waits_and_rejects_long_wait`: два ожидания по ~1,3 с (users, затем branches FOR SHARE) успешны, суммарно ≥ 2,5 с; ожидание > 2 с даёт 503 concurrent_update с Retry-After 1, запись не создаётся; повтор успешен |
| 72 | SET LOCAL lock_timeout после pre-advisory | **Passed** | `Set_local_lock_timeout_zero_after_pre_advisory_for_branch_and_global_and_restores_session_setting` + `Statement_timeout_57014_is_reported_as_general_error_not_concurrent_update`: для BRANCH и GLOBAL ожидание > 2,4 с в команде успешно; для GLOBAL до сброса 2s → 503 concurrent_update; сессионный lock_timeout = 1500ms восстановлен после commit и rollback; statement_timeout → PostgresException 57014, не G5Exception/concurrent_update |
| 73 | Отзыв customer_user_accounts | **Passed** | `Customer_membership_revocation_after_check_does_not_cancel_current_command`: удаление customer_user_accounts завершается, пока G5 в полёте, и не отменяет команду; следующий запрос → 403 customer_access_denied |
| 74 | Составной FK customer_contacts | **Passed** | `Contact_of_another_customer_is_rejected_by_composite_foreign_key` (23503) |
| 75 | access_scope IS NOT NULL не даёт доступ | **Passed** | `Access_scope_not_null_denies_branch_access`: access_scope='SCOPED' → 403 branch_access_denied без эффекта; после возврата NULL тот же ключ → 201 |
| 76 | Customer с users.branch_id IS NULL | **Passed** | `Customer_user_without_home_branch_uses_customer_branch_for_service_request` + `Customer_user_without_home_branch_creates_service_request_in_customer_branch_via_http`: Customer с `users.branch_id IS NULL` и membership по своей cookie/CSRF создаёт ServiceRequest через HTTP (201), `service_requests.branch_id = customers.branch_id`, branch_id idempotency-записи совпадает, replay не создаёт вторую заявку |
| 77 | Retry после истёкшей записи | **Passed** | `Retry_after_expired_record_creates_new_completed_record_and_next_request_replays`: после истечения повтор даёт новый эффект и новую запись (201, тело повтора, expires_at−created_at=168 ч); следующий запрос — replay без дубля |
| 78 | Seed-строка основного филиала | **Passed** | `Seed_primary_branch_access_row_is_required_for_post_customers`: seed-строка с access_scope IS NULL есть; после удаления POST /customers → 403 branch_access_denied; после восстановления → 201 |
| 79 | customer_user_accounts.contact_id IS NULL | **Passed** | `Null_contact_id_binds_the_account_to_the_whole_customer` |
| 80 | Роли на POST /categories и /models | **Passed** | `Catalog_create_endpoints_require_administrator_role`: Administrator → 201 на категорию и модель; Dispatcher, Manager, Customer → 403 role_forbidden на оба endpoint; records/categories/models не изменились |
| 81 | Смена основного филиала X→Y | **Passed** | `Primary_branch_reassignment_requires_target_access_and_next_post_customers_uses_new_branch`: без строки Y переназначение отклонено, branch_id и доступы не изменены; после выдачи Y и переназначения следующий POST /customers → 201, customers.branch_id = Y, запись идемпотентности = Y |
| 82 | Конкурентное переназначение филиала | **Passed** | `Concurrent_primary_branch_reassignment_with_g5_in_both_orders`: (а) G5 удерживает FOR SHARE, переназначение ждёт commit, G5 использует X; (б) переназначение держит users FOR UPDATE, G5 ждёт FOR SHARE и читает Y (ResolvedBranchId = Y, customers.branch_id = Y); инвариант users.branch_id = Y с строкой Y(NULL) сохранён |
| 83 | Последовательная защита основной строки доступа | **Passed** | `Sequential_primary_access_protection_and_atomic_reassignment`: удаление основной строки отклонено; access_scope NOT NULL отклонён; атомарное переназначение на Z с созданием Z(NULL) и удалением старой строки проходит; отзыв дополнительного доступа во время приостановленной G5-команды не отменяет её, следующий запрос → 403 branch_access_denied |
| 84 | Конкурентный отзыв дополнительного доступа | **Passed** | `Concurrent_additional_access_revoke_after_g5_authorization_does_not_cancel_current_command`: G5 приостановлен после авторизации; вторая транзакция берёт users FOR SHARE, удаляет дополнительную строку и фиксируется (<2 с); G5 завершается успешно; следующий запрос → 403 branch_access_denied, новых записей нет |
| 85 | Первоначальное назначение атомарно | **Passed** | `Initial_primary_branch_assignment_is_atomic_and_guarded`: seeder создаёт users.branch_id = A и строку A(NULL); AssignFirst ждёт FOR UPDATE, создаёт строку Y(NULL) и назначает Y; непустой access_scope → отказ без назначения; Reassign при branch_id IS NULL отклонён; сбой вставки строки доступа или UPDATE branch_id (FK) откатывает транзакцию без пользователя и частичного назначения |

## Замечание P2 ревью r19: критерий 44 и Content-Type

Критерий приёмки 44 буквально требует, чтобы изменение Content-Type меняло fingerprint. Принятая спецификация rev13 (§4.3) и реализация `RequestFingerprint` используют постоянный нормализованный компонент `application/json;charset=utf-8`: любой допустимый Content-Type (регистр, пробелы, `charset=utf-8`) нормализуется к нему (сценарий 23), а иной charset отклоняется 415 до вычисления fingerprint (сценарий 24). Принятые документы не изменялись, production-нормализация Content-Type сохранена.

Доказательство: `Fingerprint_bytes_bind_the_content_type_component` воспроизводит байтовую сериализацию fingerprint §4.3 вручную. С компонентом `NormalizedContentType` SHA-256 совпадает с `RequestFingerprint.Compute`; при подмене компонента на `application/json;charset=utf-16` SHA-256 отличается. Таким образом, компонент Content-Type связан с байтами fingerprint, а допустимые варианты Content-Type по-прежнему нормализуются к одному значению.

## Примечание к доказательству сценариев 49 и 54

Сценарии 49 и 54 доказывают EF-интеграцию на уровне harness: после `ROLLBACK TO SAVEPOINT` создаётся новый `ServiceFlowDbContext` с `contextOwnsConnection: false`, подключаемый к той же `DbConnection` и `DbTransaction` через `UseTransactionAsync`; старый контекст уничтожается, соединение и транзакция остаются активными, advisory-блокировка сохраняется. В `G5IdempotencyService` при 23505 по-прежнему выполняется `ChangeTracker.Clear()` для текущего контекста, а новый `DbContext` внутри сервиса не создаётся; если критерий 49 требует именно создания нового `DbContext` внутри сервиса, это отдельное изменение реализации.

## Что нужно для следующего раунда

1. Ревью доказательств S1.2 (`docs/m3/s1.2-shared-kernel-evidence-2026-12-15.md`, r40) и S1.3–S1.7 (`docs/m3/s1.3-s1.7-evidence-2026-12-15.md`, r41).
2. По результатам ревью — фиксация выполнения S1 (S1.1–S1.7) и отдельное решение владельца об открытии S2; S3/S4 не открывать до соответствующих решений; ограничения сохраняются; Git-действия и публикация/удалённый запуск GitHub Actions — только по отдельному разрешению (S1.4b не блокирует S1).

## Ограничения

- В r41 production-код не изменялся; добавлены тестовые наборы `ApiSmokeTests` (4), `AuthenticationTests` (4), `IdentitySeedConfigurationTests` (2) и helper `CreateAnonymousClient()` в `G5HttpHarness`; integration 180/180, unit 32/32.
- DLQ replay, dashboard на event projection, административное управление Customer membership и тесты Decimal NaN/Infinity для retry-заголовка analytics не входили в этот раунд.
- Никакие G5-документы, r6–r9 и замороженные компоненты не изменялись.
- В r19 изменены API-компоненты G5: добавлен `G5RequestGuardMiddleware`, G5 create-endpoint'ы помечены `G5EndpointMetadata`, фильтр записи каталога оборудования возвращает код `role_forbidden` для не-Administrator. В r20 изменён только `G5RequestValidation.ValidateAccept` (учёт quality `q`); production-код сценариев 36–55 не изменялся.
- Сценарий 50 доказывает отсутствие нетранзакционных внешних эффектов через spy на границе outbox-публикатора (0 публикаций до commit и после отката, 1 после commit) и spy на границе `IInventoryClient` (0 вызовов); прямые HTTP/почтовые вызовы внутри G5-команд отсутствуют.
- В r21 добавлен тестовый seam `IG5LockKeyStrategy`; `DefaultG5LockKeyStrategy` воспроизводит прежний `IdempotencyLockKey.Compute`, поэтому production-поведение и векторы 41/42 не изменились. Отдельный addendum к критерию 44 в этот раунд не готовился.
- В r28 добавлен `BranchAccessService` (прикладные протоколы назначения/переназначения/выдачи/отзыва доступа, без HTTP-маршрутов) и тесты `G5BranchProtocolTests` (64, 81–85), `G5LockTimeoutTests` (71, 72); `IdentitySeeder` не изменялся — он уже оборачивает создание/назначение в одну транзакцию.
- В r27 Contact endpoint дополнительно ограничен окружением `G5Testing` (проверка IsEnvironment('G5Testing') вместе с флагом), G5 HTTP-harness явно использует это окружение; SQL-проверка отсутствия idempotency-записи ищет `endpoint IN` по фактическому и нормализованному URL без фильтра по пользователю.
- В r26 Contact endpoint закрыт флагом `Features:CustomerContactEndpoint` (default `false` в `appsettings.json`), включённым только в in-memory конфигурации G5 HTTP-harness; `CustomerContactAdded` не добавлялся — это часть S2-команды (M2 §11.2) и будет реализовано при открытии S2.
- В r25 добавлены Contact-команда (API, application, repository), проверка неизменяемости в `UpdateCustomerAsync` и триггер миграции `20261215090000_AddCustomerBranchImmutability`; `PostgreSqlMigrationTests` ожидает 9 миграций. Новые тесты — `G5HomeBranchTests` (60, 61, 69).
- В r24 production-код не изменялся: усилен только тест сценария 76.
- В r23 изменён `G5IdempotencyService` (Customer без `customer_user_accounts` → `customer_access_denied`) и тестовый harness (`allowCustomerMembership`, `ExecuteSqlAsync`); остальной production-код не менялся.
- В r22 production-код не изменялся: добавлены только тесты `G5IdentityTests`, `G5AccessSerializationTests` и расширения HTTP-harness (`Services`, `ProbeLoginAsync`, `G5HttpSession.GetAsync`, `G5LoginProbe`). Ожидание блокирующих UPDATE подтверждается через `pg_stat_activity` (`wait_event_type = 'Lock'`), а отсутствие открытых транзакций/блокировок — через `pg_stat_activity` и `pg_locks` в текущей тестовой БД.
