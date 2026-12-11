# S1 — Risk Register Note

- **Дата:** 2026-12-11
- **Статус:** r2 NuGet Audit mitigation подтверждена пользователем; maintenance r3 применён и локально проверен 2026-12-11.
- **Область:** S1.1 / S1.3 / S1.4a и отдельное обслуживание зависимостей.

## 1. Пустая миграция `InitialCreate`

`20261211075239_InitialCreate` не создаёт таблиц. Это осознанный baseline: в S1 ещё нет mapping’а доменных сущностей, поэтому проверяется только инфраструктура миграций (применение, история, откат).

**Триггер пересмотра:** при добавлении первой persistence-модели домена сформировать полноценную миграцию схемы. Пустой baseline нельзя считать схемой хранения.

## 2. NuGet Audit: r2 и maintenance r3

### Исторически проверенное состояние r2

В r2 `Microsoft.EntityFrameworkCore.Design` 10.0.0 через design-time цепочку `Microsoft.Build.Tasks.Core` 17.14.28 и `Microsoft.CodeAnalysis.Workspaces.MSBuild` 4.14.0 подтягивал криптографические пакеты. В r2 были закреплены:

| Пакет | Версия r2 | Исправленные версии относительно advisory r2 |
| --- | --- | --- |
| `System.Security.Cryptography.Pkcs` | 10.0.13 | 9.0.21; 10.0.13 |
| `System.Security.Cryptography.Xml` | 10.0.13 | 9.0.21; 10.0.13 |

Широкое подавление `NU1902/NU1903` было удалено. Пользовательский локальный прогон r2 сообщил:

- `dotnet list package --vulnerable --include-transitive`: уязвимых пакетов не обнаружено в `ServiceFlow.Infrastructure` и `ServiceFlow.Api`;
- `dotnet nuget why`: design-time ветви разрешались в Pkcs/Xml 10.0.13;
- Release publish: сборок Pkcs/Xml и их записей в `ServiceFlow.Api.deps.json` не было;
- в publish оставались 46 файлов EF Design/BuildHost.

Эти результаты относятся **только к r2 и версиям 10.0.13**. Они не являются результатами аудита новой версии r3.

### Изменения r3

В maintenance r3 прямые ссылки обновлены:

| Проект | Пакет | r2 | r3 |
| --- | --- | --- | --- |
| `ServiceFlow.Api` | `System.Security.Cryptography.Pkcs` | 10.0.13 | **10.0.16** |
| `ServiceFlow.Infrastructure` | `System.Security.Cryptography.Pkcs` | 10.0.13 | **10.0.16** |
| `ServiceFlow.Infrastructure` | `System.Security.Cryptography.Xml` | 10.0.13 | **10.0.16** |

NuGet Gallery указывает для обеих версий 10.0.16 дату публикации 2026-12-08:

- https://www.nuget.org/packages/System.Security.Cryptography.Pkcs/10.0.16
- https://www.nuget.org/packages/System.Security.Cryptography.Xml/10.0.16

### Проверка r3 — выполнена локально

1. `dotnet list ... package --vulnerable --include-transitive`: уязвимых пакетов не обнаружено в `ServiceFlow.Infrastructure` и `ServiceFlow.Api`.
2. `dotnet list ... package --include-transitive`: Pkcs и Xml разрешаются в **10.0.16** (в Api — Pkcs 10.0.16; Xml в Api не требуется).
3. `dotnet build ServiceFlow.sln -c Release`: 0 ошибок, 0 предупреждений.
4. `dotnet test ServiceFlow.sln -c Release --no-build` с PostgreSQL 18: **62/62 passed** (11 unit + 51 integration), включая новый rollback-тест.
5. `dotnet publish ... -c Release`: 68 файлов; Pkcs/Xml-сборок — 0, записей Pkcs/Xml в `ServiceFlow.Api.deps.json` — 0; Design/BuildHost — 46 файлов.
6. `dotnet ef migrations list` и `database update`: работают; схема не менялась, БД уже up to date.

**Статус NuGet Audit для r3:** закрыт по результатам локального прогона. Предупреждения `NU1902/NU1903` не подавляются.

**Триггер пересмотра:** обновление EF Design, EF Core, .NET SDK/runtime или Npgsql; новое advisory; изменение publish-профиля/артефакта.

## 3. EF Design / BuildHost в publish

В пользовательской publish-проверке r2 обнаружено 46 файлов EF Design/BuildHost и соответствующие записи в `.deps.json`. `PrivateAssets=all` не удалял design-time assets из publish текущего проекта.

**Остаточный hardening:** до релизной упаковки оценить отдельный design-time host или способ исключения BuildHost из runtime publish. Это не подменять утверждением о наличии уязвимости: в r2 NuGet Audit уязвимых пакетов не обнаружил.

## 4. S1.3 — транзакции

`TransactionHelper` при rollback использует `CancellationToken.None`. Если rollback завершается исключением, исходное исключение операции сохраняется, а ошибка rollback добавляется в `Exception.Data["TransactionRollbackException"]`.

В maintenance r3 добавлен PostgreSQL integration test `Preserves_operation_exception_when_rollback_fails`: тест создаёт таблицу в транзакции, закрывает соединение, провоцируя ошибку rollback на стороне провайдера, и проверяет, что исходное исключение остаётся выброшенным, а ошибка rollback сохранена в `Exception.Data`.

**Статус нового теста:** проходит в локальном прогоне 62/62 с PostgreSQL 18.

Абстракция транзакции на уровне Application остаётся будущей задачей: `TransactionHelper` находится в Infrastructure, и Application не должен зависеть от Infrastructure. Это потребуется до сложных атомарных use case по G1; текущая архитектура самовольно не менялась.

## 5. S1.4a — PostgreSQL test harness

`DisposablePostgresDatabase` в r2 очищает только пул своей строки подключения через `NpgsqlConnection.ClearPool`; очистка всех пулов процесса не используется.

## 6. Границы и статус

- ADR, ER, M2, Master Plan, Roadmap и S0 не изменялись.
- Миграции и схема БД не изменялись.
- CI workflow не изменялся.
- Коммиты и push не выполнялись.
- S1.1, S1.3 и S1.4a приняты на r2.
- Maintenance r3 применён; пакеты 10.0.16 и 62 теста проверены локально.
- S1.4b ожидает отдельного разрешения на push и удалённый запуск GitHub Actions.
- S1 целиком остаётся открытым из-за S1.4b.
