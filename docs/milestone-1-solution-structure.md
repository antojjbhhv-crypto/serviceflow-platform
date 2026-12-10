# Milestone 1 — структура решения ServiceFlow

- **Статус:** Draft, rev 1.1 (на ревью)
- **Дата:** 2026-12-10
- **Основание:** [ADR-0001](adr/0001-architecture-and-boundaries.md) rev 5.1, [ER-диаграмма](er-diagram.md) rev 5.1, [Milestone 0 Issues](milestone-0-issues.md) rev 5.1
- **Границы:** только проектирование структуры; без исходного кода, solution, Docker, UI, Python и 1С
- **Главное решение:** модульный монолит, а не микросервисы

## 0. Назначение и границы

### 0.1. Что фиксирует документ

Документ определяет целевое устройство `ServiceFlow.sln` до создания самого solution:

- состав проектов и их ответственность;
- допустимые и запрещённые ссылки между проектами;
- правила DI и точку сборки;
- границы модулей внутри `Domain` и `Application`;
- назначение тестовых проектов;
- внешние контуры, которые не входят в .NET solution;
- порядок bootstrap и критерии готовности Milestone 1.

Документ не содержит кода, схем EF Core, миграций, контроллеров, эндпоинтов, Docker-файлов и конфигурации CI. Ничего из перечисленного не создаётся на этапе проектирования.

### 0.2. Что не меняется

Утверждённые документы Milestone 0 rev 5.1 остаются неизменным baseline:

- [ADR-0001](adr/0001-architecture-and-boundaries.md);
- [ER-диаграмма](er-diagram.md);
- [Milestone 0 Issues](milestone-0-issues.md).

Этот документ не переопределяет их. При конфликте приоритет имеют ADR и ER rev 5.1. Изменение утверждённых границ допускается только отдельным решением и новой ревизией соответствующего артефакта.

### 0.3. Модульный монолит

`ServiceFlow` — **один deployable ASP.NET Core процесс** с внутренним разделением на модули.

- Модули не являются отдельными сервисами.
- У модулей нет собственных баз данных.
- Между модулями нет HTTP/gRPC-вызовов.
- RabbitMQ используется для внешнего аналитического контура и outbox, а не как транспорт между модулями.
- Границы модулей обеспечиваются структурой solution, правилами ссылок, пространствами имён и architecture tests.

Выделение отдельного сервиса возможно только после появления реальной причины и отдельного ADR. В Milestone 1 такое выделение не планируется.

### 0.4. Открытые вопросы ADR

Документ не закрывает открытые вопросы ADR §5: точный контракт 1С и параметры хранения 30/90/365 дней, включая политику `audit_logs`. Они должны быть решены до начала реализации M1; структура проекта их не подменяет.

## 1. Структура `ServiceFlow.sln`

### 1.1. Целевое дерево репозитория

```text
serviceflow-platform/
├── ServiceFlow.sln
├── global.json
├── Directory.Build.props
├── docs/
│   ├── adr/
│   │   └── 0001-architecture-and-boundaries.md
│   ├── er-diagram.md
│   ├── milestone-0-issues.md
│   └── milestone-1-solution-structure.md
├── src/
│   ├── ServiceFlow.Api/
│   ├── ServiceFlow.Domain/
│   ├── ServiceFlow.Application/
│   ├── ServiceFlow.Infrastructure/
│   └── ServiceFlow.Integration.OneC/
└── tests/
    ├── ServiceFlow.UnitTests/
    └── ServiceFlow.IntegrationTests/
```

Каталоги `frontend/`, `analytics/`, `onec/`, `docker/` появятся на последующих этапах и не входят в .NET solution Milestone 1.

`docs/reviews/` остаётся локальным артефактом ревью и не должен попадать в коммиты.

### 1.2. Проекты и ответственность

| Проект | Ответственность | Тип |
| --- | --- | --- |
| `ServiceFlow.Api` | HTTP-хост, composition root, middleware, OpenAPI, health checks, аутентификация/авторизация на уровне ASP.NET Core | `web` |
| `ServiceFlow.Domain` | Сущности, value objects, статусы, доменные события, инварианты | `classlib` |
| `ServiceFlow.Application` | Use cases, команды, запросы, порты, DTO, координация модулей | `classlib` |
| `ServiceFlow.Infrastructure` | EF Core, PostgreSQL, Identity stores, файлы, RabbitMQ, outbox/inbox, время, фоновые задачи | `classlib` |
| `ServiceFlow.Integration.OneC` | HTTP-клиент 1С, контракты обмена, маппинг, тайм-ауты и ограниченные транспортные повторы | `classlib` |
| `ServiceFlow.UnitTests` | Быстрые тесты домена, application-логики и маппинга без БД и HTTP | `xunit` |
| `ServiceFlow.IntegrationTests` | Тесты API, БД, outbox/inbox, контрактов и architecture tests | `xunit` |

`ServiceFlow.Api` не содержит бизнес-логики. Контроллеры/эндпоинты только преобразуют HTTP-запрос в команду или запрос `Application` и возвращают результат.

### 1.3. Внутренняя структура слоёв

Модули — это **папки и пространства имён**, а не отдельные проекты. Это сохраняет один deployable процесс и не создаёт лишних сборок.

```text
ServiceFlow.Domain/
├── SharedKernel/
├── Authentication/
├── Customers/
├── Equipment/
├── ServiceRequests/
├── WorkOrders/
├── Scheduling/
├── Parts/
├── Integrations/
├── Notifications/
├── Reporting/
└── Audit/

ServiceFlow.Application/
├── Abstractions/
│   ├── Context/
│   ├── Integration/
│   ├── Messaging/
│   ├── Persistence/
│   ├── Storage/
│   └── Time/
├── Common/
├── Authentication/
├── Customers/
├── Equipment/
├── ServiceRequests/
├── WorkOrders/
├── Scheduling/
├── Parts/
├── Integrations/
├── Notifications/
├── Reporting/
└── Audit/

ServiceFlow.Infrastructure/
├── Persistence/
│   ├── ServiceFlowDbContext.cs
│   └── Configurations/<Module>/
├── Identity/
├── Files/
├── Messaging/
├── Time/
└── BackgroundJobs/

ServiceFlow.Integration.OneC/
├── Contracts/
├── Http/
├── Mapping/
└── DependencyInjection/
```

`SharedKernel` содержит только примитивы и абстракции, не принадлежащие бизнес-модулю: идентификаторы, `Money`, `BranchId`, базовые типы сущностей, `DomainEvent`. Он не содержит бизнес-правил и outbound-портов и не зависит от модулей.

`Application/Abstractions` содержит только исходящие технические порты и контекстный адаптер:

- `Persistence`: `IUnitOfWork`;
- `Messaging`: `IOutbox`, `IInbox`;
- `Storage`: `IAttachmentStore`;
- `Time`: `IClock`;
- `Integration`: `IOneCClient`;
- `Context`: `ICurrentUser` (реализуется в `Api`).

Прикладные сервисы и контракты модулей реализуются внутри `Application`: `Application/<Module>/Contracts` и `Application/<Module>/...`. Они не являются outbound-портами. Примеры: `IBranchDirectory`, `IBranchScope`, `ICustomerDirectory`, `IEquipmentDirectory`, `IServiceRequestLookup`, `IWorkOrderService`, `ISchedulingService`, `IPartsService`, `IIntegrationService`, `INotificationPublisher`, `IReportingQueries`, `IAuditWriter`.

Имена конкретных интерфейсов ориентировочные; их точные сигнатуры фиксируются при реализации, но разделение «application-контракт vs outbound-порт» не меняется без отдельного решения.

## 2. Граф зависимостей

### 2.1. Направление ссылок

Стрелка `A → B` означает «проект A ссылается на проект B».

```text
ServiceFlow.Domain
        ↑
ServiceFlow.Application
        ↑
        ├── ServiceFlow.Infrastructure
        └── ServiceFlow.Integration.OneC

ServiceFlow.Api
        ├── ServiceFlow.Application
        ├── ServiceFlow.Infrastructure
        └── ServiceFlow.Integration.OneC

ServiceFlow.UnitTests
        ├── ServiceFlow.Domain
        ├── ServiceFlow.Application
        └── ServiceFlow.Integration.OneC

ServiceFlow.IntegrationTests
        ├── ServiceFlow.Api
        ├── ServiceFlow.Application
        ├── ServiceFlow.Domain
        ├── ServiceFlow.Infrastructure
        └── ServiceFlow.Integration.OneC
```

`Domain` не ссылается ни на один проект. `Application` не ссылается на `Infrastructure`, `Integration.OneC` или `Api`.

### 2.2. Разрешённые и запрещённые ссылки

| Проект | Прямые ссылки | Запрещено |
| --- | --- | --- |
| `ServiceFlow.Domain` | нет | любые проекты solution |
| `ServiceFlow.Application` | `Domain` | `Infrastructure`, `Integration.OneC`, `Api`, тесты |
| `ServiceFlow.Infrastructure` | `Application`, `Domain` | `Integration.OneC`, `Api`, тесты |
| `ServiceFlow.Integration.OneC` | `Application`, `Domain` | `Infrastructure`, `Api`, тесты |
| `ServiceFlow.Api` | `Application`, `Infrastructure`, `Integration.OneC` | тесты; прямая ссылка на `Domain` не добавляется |
| `ServiceFlow.UnitTests` | `Domain`, `Application`, `Integration.OneC` | `Api`, `Infrastructure` |
| `ServiceFlow.IntegrationTests` | все production-проекты | обратные ссылки из production-проектов |

Дополнительные правила:

- `Infrastructure` и `Integration.OneC` не ссылаются друг на друга; их связывает только composition root в `Api`;
- production-проекты никогда не ссылаются на тестовые проекты;
- `Api` не использует типы `Domain` напрямую, даже если они доступны транзитивно;
- `UnitTests` не поднимает БД, HTTP-сервер и не использует `WebApplicationFactory`;
- `IntegrationTests` может ссылаться на все production-проекты, потому что проверяет собранную систему и архитектурные правила.

ProjectReference защищает только уровень сборок. Границы модулей внутри одной сборки проверяются architecture tests (см. §3.4).

### 2.3. Правила DI

- Единственная точка сборки — `ServiceFlow.Api` (`Program.cs` и `Composition/`).
- `Infrastructure` предоставляет `AddInfrastructure(...)`, `Integration.OneC` — `AddOneCIntegration(...)`.
- Регистрация application-обработчиков и модулей выполняется в `Api/Composition/<Module>.cs`; `Application` не получает зависимость на DI-контейнер.
- Контроллеры и эндпоинты зависят от application-контрактов, а не от `DbContext`, `HttpClient` или конкретных реализаций.
- Сервис-локатор запрещён; используется constructor injection.
- `DbContext` и unit of work — scoped; `HttpClient` — через factory; фоновые обработчики создают собственный scope.
- Секреты и строки подключения не хранятся в коде и не коммитятся.

## 3. Границы модулей

### 3.1. Состав модулей

Таблица описывает зависимости на уровне Application-модулей (namespaces), а не только ProjectReference.

| Модуль | Ответственность | Владеет таблицами | Публичные контракты | Допустимые зависимости |
| --- | --- | --- | --- | --- |
| `Authentication` | Identity, RBAC, доступ к филиалам, справочник филиалов | `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens`, `user_branch_access`, `branches` | `IBranchDirectory`, `IUserDirectory`, `IBranchScope` | `SharedKernel` |
| `Customers` | Клиенты, контактные лица, привязка учётных записей | `customers`, `customer_contacts`, `customer_user_accounts` | `ICustomerDirectory` | `Authentication`, `SharedKernel` |
| `Equipment` | Категории, модели и единицы оборудования | `equipment_categories`, `equipment_models`, `assets` | `IEquipmentDirectory` | `Customers`, `Authentication`, `SharedKernel` |
| `ServiceRequests` | Приём, триаж и жизненный цикл заявки | `service_requests` | `IServiceRequestLookup`, `IServiceRequestStatusService` | `Customers`, `Equipment`, `Authentication`, `SharedKernel` |
| `WorkOrders` | Ремонтные заказы, диагностика, работы, сметы, качество | `work_orders`, `diagnostics`, `repair_tasks`, `work_logs`, `estimates`, `estimate_items` | `IWorkOrderService` | `ServiceRequests`, `Customers`, `Equipment`, `Scheduling`, `Parts`, `Authentication`, `SharedKernel` |
| `Scheduling` | Назначения, расписание, пересечения техников | `appointments` | `ISchedulingService` | `Authentication`, `SharedKernel` |
| `Parts` | Справочник запчастей, снимки остатков, резервы, расход | `parts`, `part_stock_snapshots`, `part_reservation_requests`, `part_reservation_items`, `consumed_parts` | `IPartsService`, `IPartsCatalog` | `Authentication`, `SharedKernel`; технический `IOutbox` |
| `Integrations` | Outbox/inbox, обмен с 1С, долговременные повторы/backoff, журнал интеграций | `integration_outbox`, `integration_inbox`, `integration_inbox_keys`, `integration_logs` | `IIntegrationService`, `IIntegrationStatusQueries` | `Parts`, `WorkOrders` (read-контракты), `IOutbox`, `IInbox`, `IOneCClient`, `SharedKernel` |
| `Notifications` | Внутрисистемные уведомления | `notifications` | `INotificationPublisher` | `Authentication`, контракты событий |
| `Reporting` | Read-only операционные отчёты для API | нет собственных таблиц | `IReportingQueries` | read-контракты модулей |
| `Audit` | Append-only журнал действий | `audit_logs` | `IAuditWriter` | контракты событий, `SharedKernel` |

`Integrations` — имя модуля во множественном числе, как в ADR. Проект реализации 1С называется `ServiceFlow.Integration.OneC` в единственном числе.

`Reporting` не дублирует Python Analytics: C#-модуль отвечает за операционные read-only запросы, Python — за аналитические витрины и KPI. Python не получает права писать в core-схему.

Технические outbound-порты `IUnitOfWork`, `IOutbox`, `IInbox`, `IAttachmentStore`, `IClock` и `IOneCClient` не являются публичными контрактами модулей. Их реализации находятся в `Infrastructure` или `Integration.OneC`; `ICurrentUser` реализуется в `Api`.

### 3.2. Общие технические компоненты

- `branches` — справочник филиалов и область доступа. В Milestone 1 он принадлежит `Authentication`; отдельный `Organization`-модуль не вводится. Если справочник разрастётся, выделение оформляется отдельным ADR.
- `attachments` — техническая возможность, а не бизнес-модуль. Контракт `IAttachmentStore` находится в `Application/Abstractions`, реализация — в `Infrastructure`. Проверка прав на вложение выполняется модулем-владельцем сущности.
- `integration_*` — зона ответственности `Integrations`; бизнес-модули не работают с этими таблицами напрямую.
- `audit_logs` — зона ответственности `Audit`; запись инициируется pipeline behavior и доменными событиями.

### 3.3. Правила взаимодействия модулей

1. Модуль не использует доменные сущности другого модуля; передаются идентификаторы, DTO или контракты.
2. Синхронные вызовы допускаются только через публичные контракты `Application`.
3. Циклические зависимости модулей запрещены.
4. `WorkOrders` вызывает `ServiceRequests`, `Scheduling` и `Parts`; обратные вызовы `Scheduling`/`Parts` в `WorkOrders` запрещены.
5. `WorkOrders` не вызывает `Integrations` напрямую; внешние запросы попадают в outbox через технический порт.
6. `Notifications` и `Audit` реагируют на события и не являются обязательными для основного цикла.
7. `Reporting` только читает; команды и запись в бизнес-таблицы запрещены.
8. Одна команда выполняется в одной транзакции; запись в outbox выполняется в той же транзакции.
9. Между модулями допустимы FK на уровне PostgreSQL, но в коде — только идентификаторы и контракты, без навигации по чужим агрегатам.
10. Domain events используются для побочных эффектов внутри процесса; integration events — для outbox и внешних контуров.
11. Retry: `Integration.OneC` отвечает за тайм-ауты и ограниченные транспортные повторы идемпотентных запросов; `Integrations`/outbox dispatcher — за долговременные повторы и backoff; вложенные retry-циклы запрещены.

### 3.4. Проверка границ

ProjectReference проверяет только уровень сборок. Границы модулей внутри `Domain` и `Application` проверяются architecture tests:

- `Application.<Module>` может ссылаться на `Domain.<Module>`, `Domain.SharedKernel`, `Application.Abstractions`, `Application.Common` и `Application.<Other>.Contracts`;
- запрещены ссылки на `Domain.<Other>` и пространства имён реализаций других модулей;
- запрещены циклы между модулями;
- `Domain` не зависит от `Application`, `Infrastructure`, `Api`;
- `Application` не использует EF Core, ASP.NET Core, `HttpClient` и `DbContext`;
- outbound-порты реализуются в `Infrastructure`/`Integration.OneC`; `ICurrentUser` — в `Api`;
- architecture tests размещаются в `IntegrationTests/Architecture` и проверяют namespaces/types, а не только ProjectReference.

## 4. Тестовые проекты

| Проект | Назначение | Ссылки | Ограничения |
| --- | --- | --- | --- |
| `ServiceFlow.UnitTests` | Доменные инварианты, application-обработчики с fake-портами, маппинг 1С | `Domain`, `Application`, `Integration.OneC` | Без БД, HTTP-сервера и `WebApplicationFactory` |
| `ServiceFlow.IntegrationTests` | API + PostgreSQL, outbox/inbox, контракты 1С против mock, architecture tests | все production-проекты | Отдельная тестовая БД; не основная база разработки |

- Оба проекта используют xUnit.
- В `IntegrationTests` допускается `WebApplicationFactory<Program>`.
- Architecture tests размещаются в `IntegrationTests/Architecture`, потому что им нужны все собранные сборки. Отдельный `ArchitectureTests`-проект в Milestone 1 не вводится.
- Тестовые проекты не ссылаются друг на друга и не используются production-кодом.
- Тестовая БД и её схема создаются отдельно; тесты не должны обращаться к базе разработки.
- Docker для тестовой БД в Milestone 1 не требуется; инфраструктура тестовой БД выбирается на следующем шаге.

## 5. Внешние контуры

| Контур | Расположение | Взаимодействие | Граница |
| --- | --- | --- | --- |
| React + TypeScript + Vite | `frontend/` | HTTP `/api/v1`, same-origin | Не входит в .NET solution; C#-ссылок нет |
| Python Analytics (FastAPI + worker) | `analytics/` | RabbitMQ, отдельная schema в том же PostgreSQL instance, read-only API | Не входит в .NET solution; не пишет в core-схему |
| 1С:Предприятие 8.3 | внешняя система | HTTP/JSON через HTTP-сервисы 1С; транспортные тайм-ауты/повторы — адаптер, долговременные — outbox | Только `ServiceFlow.Integration.OneC`; прямой доступ к БД 1С запрещён |
| Mock-1С | отдельный сервис/контейнер | тот же JSON-контракт | Не входит в .NET solution; используется для автономных тестов |
| PostgreSQL 18 | инфраструктура | EF Core/Npgsql | Не проект solution; one core DB |
| RabbitMQ | инфраструктура | outbox publisher/consumer | Не проект solution; не транспорт между модулями |
| Docker Compose | `docker/` | запуск контуров | Не входит в Milestone 1 |

React, Python и 1С не смешиваются с внутренними проектами .NET solution. Их контракты фиксируются отдельно; наличие общего HTTP-контракта не создаёт ссылку на C#-проект.

## 6. Порядок bootstrap

### 6.1. Предусловия

- Milestone 0 rev 5.1 утверждён и опубликован.
- `ServiceFlow.sln` ещё не создан.
- Установлен .NET SDK 10.0.405.
- Рабочее дерево чистое, кроме локального `docs/reviews/`.
- Утверждённые ADR, ER и Issues не изменяются.

### 6.2. Шаги

1. Создать solution `ServiceFlow.sln` в корне репозитория.
2. Создать пять production-проектов в `src/`:
   - `ServiceFlow.Domain` — `classlib`;
   - `ServiceFlow.Application` — `classlib`;
   - `ServiceFlow.Infrastructure` — `classlib`;
   - `ServiceFlow.Integration.OneC` — `classlib`;
   - `ServiceFlow.Api` — минимальный `web`-хост без бизнес-эндпоинтов.
3. Создать два тестовых проекта в `tests/`:
   - `ServiceFlow.UnitTests` — `xunit`;
   - `ServiceFlow.IntegrationTests` — `xunit`.
4. Добавить все проекты в solution; сгруппировать их в solution folders `src` и `tests`.
5. Удалить шаблонные `Class1.cs` и шаблонные тестовые классы; в `Api` оставить только минимальный hosting.
6. Добавить project references строго по таблице §2.2.
7. Добавить минимальную конфигурацию:
   - `global.json` с SDK `10.0.405` и `rollForward: latestPatch`;
   - `Directory.Build.props` с `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`.
8. Выполнить `dotnet build ServiceFlow.sln`.
9. Проверить ссылки через `dotnet list <project> reference` и убедиться, что запрещённых ссылок нет.
10. Выполнить `dotnet test ServiceFlow.sln`; оба тестовых проекта должны обнаруживаться, даже если тестов пока нет.
11. Добавить architecture tests в `IntegrationTests/Architecture` и проверить границы.
12. Закоммитить только структуру и минимальную конфигурацию; `docs/reviews/` не добавлять.

Пример команд создания проектов (выполняется только на этапе 3, не в рамках этого документа):

```powershell
dotnet new sln --name ServiceFlow --format sln
dotnet new classlib -n ServiceFlow.Domain -o src/ServiceFlow.Domain
dotnet new classlib -n ServiceFlow.Application -o src/ServiceFlow.Application
dotnet new classlib -n ServiceFlow.Infrastructure -o src/ServiceFlow.Infrastructure
dotnet new classlib -n ServiceFlow.Integration.OneC -o src/ServiceFlow.Integration.OneC
dotnet new web -n ServiceFlow.Api -o src/ServiceFlow.Api
dotnet new xunit -n ServiceFlow.UnitTests -o tests/ServiceFlow.UnitTests
dotnet new xunit -n ServiceFlow.IntegrationTests -o tests/ServiceFlow.IntegrationTests
```

### 6.3. Что не добавляется на bootstrap

- EF Core-пакеты, миграции и `DbContext`-конфигурации;
- ASP.NET Core Identity-регистрация и реальная аутентификация;
- контроллеры, эндпоинты и бизнес-команды;
- RabbitMQ, outbox publisher, Python и 1С-клиент;
- Docker, CI, frontend и тестовая БД;
- README, лицензия и иные документы, не утверждённые в Milestone 0.

## 7. Критерии готовности Milestone 1

### 7.1. Bootstrap-checkpoint

- [ ] `ServiceFlow.sln` существует и содержит ровно пять production-проектов и два тестовых.
- [ ] `dotnet build ServiceFlow.sln` завершается успешно.
- [ ] `dotnet test ServiceFlow.sln` обнаруживает оба тестовых проекта.
- [ ] `dotnet list ... reference` подтверждает ссылки из §2.2.
- [ ] В `Domain` нет ссылок на другие проекты.
- [ ] `Application` ссылается только на `Domain`.
- [ ] `Infrastructure` и `Integration.OneC` не ссылаются друг на друга.
- [ ] `Api` не содержит бизнес-логики и не ссылается на тесты.
- [ ] В репозитории нет кода бизнес-логики, миграций, Docker и frontend/Python/1С.
- [ ] Утверждённые ADR, ER и Issues rev 5.1 не изменены.
- [ ] `docs/reviews/` не добавлен в commit.

### 7.2. Architecture acceptance

- [ ] Architecture tests подтверждают запрет ссылок из §2.2 и проверяют namespaces/types модулей, а не только ProjectReference.
- [ ] Нет циклических зависимостей между модулями.
- [ ] Нет прямых обращений к чужим доменным сущностям.
- [ ] Outbound-порты (`IUnitOfWork`, `IOutbox`, `IInbox`, `IAttachmentStore`, `IClock`, `IOneCClient`) реализованы только в `Infrastructure`/`Integration.OneC`.
- [ ] `ICurrentUser` реализован в `Api`; application-сервисы и контракты модулей — в `Application`.
- [ ] Retry разделён: транспортные повторы — `Integration.OneC`, долговременные — `Integrations`/outbox.
- [ ] Composition root находится только в `Api`.
- [ ] `Reporting` не содержит команд записи.
- [ ] `Integrations` не получает доступ к БД 1С и не подменяет `Parts`.
- [ ] `Notifications` и `Audit` не блокируют основной цикл ремонта.

## 8. Принятые решения и границы этапа

### 8.1. Принятые решения

- Модули — папки и namespaces внутри `Domain`/`Application`, а не отдельные проекты.
- Один core-`DbContext` и одна PostgreSQL-база; отдельные БД на модуль не создаются.
- `SharedKernel` минимален и не содержит бизнес-логики.
- `branches` в Milestone 1 принадлежит `Authentication`.
- `attachments` — техническая возможность, не отдельный модуль.
- `Reporting` — read-only; Python Analytics остаётся отдельным контуром.
- Architecture tests живут в `IntegrationTests`; отдельный проект не вводится.
- Библиотеки MediatR, FluentValidation, AutoMapper и аналогичные в Milestone 1 не выбираются; структура не должна от них зависеть.

### 8.2. Вне границ Milestone 1

- реализация бизнес-логики и API-эндпоинтов;
- EF Core-модель, миграции и наполнение БД;
- аутентификация и UI;
- Docker, CI/CD, тестовая БД;
- React, Python, 1С и mock-1С;
- разбиение на микросервисы и отдельные БД.

## 9. Ссылки

- [ADR-0001 — архитектура и границы](adr/0001-architecture-and-boundaries.md)
- [ER-диаграмма и модель данных](er-diagram.md)
- [Milestone 0 — черновики GitHub Issues](milestone-0-issues.md)
