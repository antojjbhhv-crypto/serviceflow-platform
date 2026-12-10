# Milestone 0 — черновики GitHub Issues

- **Статус:** Draft, rev 5.1 (локально, до создания репозитория)
- **Milestone:** `M0 — Architecture & Contracts`
- **ADR:** [docs/adr/0001-architecture-and-boundaries.md](adr/0001-architecture-and-boundaries.md)
- **ER:** [docs/er-diagram.md](er-diagram.md)
- **Цель:** утвердить архитектуру, модель данных, контракты и план bootstrap до написания кода приложения.
- **Ограничение:** в Milestone 0 не создаются ASP.NET Core-каркас, UI, Docker-инфраструктура и Python-сервисы. Только документы, схемы, контракты и планы.

## Как использовать

1. Проверить ADR, ER-диаграмму и этот файл.
2. После утверждения — создать `antojjbhhv-crypto/serviceflow-platform`.
3. Создать labels и milestone `M0 — Architecture & Contracts`.
4. Импортировать issues по разделам ниже (по одному issue на раздел).
5. Закрыть Milestone 0 только после выполнения Definition of Done.

## Предлагаемые labels

| Label | Назначение |
| --- | --- |
| `type: docs` | Документация и проектирование |
| `type: decision` | Требует архитектурного решения |
| `area: architecture` | Границы модулей, стек, deployment-подход |
| `area: data` | ER-модель, ограничения, миграции |
| `area: api` | REST-контракт, ошибки, версионирование |
| `area: security` | Аутентификация, RBAC, защита |
| `area: integration` | 1С, mock, outbox/inbox, идемпотентность |
| `area: quality` | Тесты, CI, Definition of Done |
| `milestone: M0` | Milestone 0 |
| `status: draft` | Черновик, не готов к исполнению |
| `blocked` | Есть зависимость |

## Граф зависимостей

```
M0-01 ADR ─┬─► M0-03 API ─────────────┐
           ├─► M0-04 RBAC/статусы ────┤
           └─► M0-06 Тесты            ├─► M0-07 План bootstrap
M0-02 ER ─────► M0-03, M0-04, M0-06   │
M0-05 1С-контракт ──► M0-06 Тесты ────┘
M0-08 Публикация репозитория ◄──── все предыдущие
```

M0-06 зависит от M0-01, M0-03 и M0-05.

---

## M0-01 — Зафиксировать ADR-0001: архитектура и границы модулей

**Labels:** `type: decision`, `area: architecture`, `milestone: M0`, `status: draft`
**Priority:** High
**Estimate:** 2–3 h
**Depends on:** —

### Контекст

Нужно зафиксировать модульный монолит на C#/.NET 10 LTS, границы модулей, ownership данных, outbox/inbox, роль RabbitMQ и Python Analytics, а также ограничения первой версии. ADR-0001 уже подготовлен как черновик.

### Deliverables

- `docs/adr/0001-architecture-and-boundaries.md` — обновлён по итогам ревью.
- Список принятых и отклонённых альтернатив с причинами.
- Перечень открытых вопросов с owner/сроком решения.

### Acceptance criteria

- [ ] Утверждены границы `Domain` / `Application` / `Infrastructure` / `Api` и правило зависимостей.
- [ ] Зафиксировано, что 1С — единственный источник складской истины; прямой доступ к БД 1С запрещён.
- [ ] Зафиксированы transactional outbox, inbox-дедупликация, идемпотентность и тайм-ауты.
- [ ] Зафиксировано, что Python Analytics не пишет в транзакционную схему и не дублирует бизнес-логику.
- [ ] Определено, что в v1 не входят микросервисы, Kubernetes, нативные приложения и ИИ-диагностика.
- [ ] Открытые вопросы из ADR имеют решение или явный срок.

### Out of scope

Создание solution, проектов, Docker Compose, установка SDK.

---

## M0-02 — Проверить ER-модель и правила целостности

**Labels:** `type: docs`, `area: data`, `milestone: M0`, `status: draft`
**Priority:** High
**Estimate:** 3–4 h
**Depends on:** M0-01

### Контекст

ER-диаграмма и ограничения подготовлены в `docs/er-diagram.md`. Нужно проверить модель на соответствие полному циклу ремонта, интеграции с 1С и аналитике, а также на отсутствие «двух истин» об остатках.

### Deliverables

- Проверенная ER-диаграмма (Mermaid) и таблица назначения таблиц.
- Список ограничений: PK/FK, unique, partial unique, check, индексы.
- Решение по спорным местам: версии смет, активный заказ на заявку, полиморфные вложения, снимки остатков.

### Acceptance criteria

- [ ] Каждый шаг жизненного цикла заявки и заказа отражён в модели.
- [ ] На заявку — не более одного активного ремонтного заказа; partial unique включает `COMPLETED` (заказ активен до `DELIVERED`).
- [ ] CHECK: для `CANCELLED` обязательны `cancel_reason_code`, `cancel_reason`, `cancelled_by`, `cancel_initiator`, `cancelled_at`; для остальных статусов эти поля NULL.
- [ ] На заказ — не более одной утверждённой сметы (partial unique).
- [ ] `ESTIMATES` — UNIQUE `(work_order_id, version)`; после `APPROVED` смета неизменяема.
- [ ] `DIAGNOSTICS.is_final=true` — один финальный протокол на заказ; после фиксации read-only.
- [ ] Кардинальности `customer_user_accounts` в Mermaid соответствуют PK/UNIQUE (`users ||--o|`, `customer_contacts o|--o|`), `contact_id` nullable.
- [ ] Составные FK защищают принадлежность: `customer_user_accounts(customer_id, contact_id) → customer_contacts(customer_id, id)`, `service_requests(customer_id, customer_contact_id) → customer_contacts(customer_id, id)`, `service_requests(customer_id, asset_id) → assets(customer_id, id)`.
- [ ] `part_reservation_requests.request_id` уникален на уровне запроса; `part_reservation_items` допускает несколько деталей на запрос.
- [ ] `part_reservation_items.reservation_request_id` — FK на `part_reservation_requests.id`; повтор при одинаковом `request_id` допускается только при совпадении `payload_hash`.
- [ ] `integration_outbox.idempotency_key` обеспечивает идемпотентность; повтор запроса не создаёт дублей, 1С хранит обработанные `requestId`.
- [ ] Все внешние идентификаторы 1С имеют уникальные индексы.
- [ ] Аудит append-only; `attachments` полиморфны и валидируются приложением.
- [ ] Время хранится в UTC; часовой пояс филиала — только для отображения/SLA.
- [ ] Схема не хранит «второй достоверный остаток».

### Out of scope

Написание EF Core-моделей и миграций.

---

## M0-03 — Спроектировать REST API v1 и единый контракт ошибок

**Labels:** `type: docs`, `area: api`, `milestone: M0`, `status: draft`
**Priority:** High
**Estimate:** 3–4 h
**Depends on:** M0-01, M0-02

### Контекст

Нужен контракт до реализации: маршруты `/api/v1`, формат ошибок, пагинация, фильтры, идемпотентность и коды ответов. Контракт должен покрывать основные роли и сценарии.

### Deliverables

- `docs/api.md` с перечнем endpoint'ов и назначением.
- `docs/openapi.yaml` — черновой OpenAPI 3.1 (может быть неполным, но валидным).
- Единый формат ошибки (`type`, `title`, `status`, `detail`, `instance`, `requestId`, `errors`).
- Правила пагинации (cursor или page/size — выбрать и обосновать).
- Правила идемпотентности для POST, создающих внешние эффекты.

### Acceptance criteria

- [ ] Покрыты auth, customers, assets, requests, work orders, estimates, appointments, parts, integrations, analytics.
- [ ] Все изменяющие операции защищены RBAC и CSRF (для cookie-сессии).
- [ ] Ошибки валидации, 401/403/404/409/422/429/500 описаны единообразно.
- [ ] Для retry-опасных POST указан `Idempotency-Key` или доменный `requestId`.
- [ ] Пагинация и фильтры описаны для списков.
- [ ] Указано версионирование и правило обратной совместимости.
- [ ] OpenAPI проходит валидацию.

### Out of scope

Реализация контроллеров и DTO.

---

## M0-04 — Зафиксировать RBAC-матрицу и статус-машины

**Labels:** `type: docs`, `area: security`, `area: architecture`, `milestone: M0`, `status: draft`
**Priority:** High
**Estimate:** 2–3 h
**Depends on:** M0-01, M0-02

### Контекст

Роли Administrator, Dispatcher, Technician, Warehouse Manager, Customer, Manager должны иметь явные права. Переходы статусов должны быть описаны как доменные команды, а не произвольная запись поля.

### Deliverables

- `docs/access-control.md` — матрица «роль × действие × ресурс».
- `docs/state-machines.md` — статусы и допустимые переходы для заявки, заказа, сметы и запроса резервирования; матрица отмены заказа.
- `docs/archiving.md` — правила архивирования и retention.
- Список запрещённых переходов и требований к причине отмены/повторного открытия.

### Acceptance criteria

- [ ] Для каждой роли перечислены разрешённые и запрещённые действия.
- [ ] Клиент видит только свои данные; проверка на сервере, не только в UI.
- [ ] Customer создаёт заявку только при membership в `customer_user_accounts` для указанного `customer_id`.
- [ ] Согласование сметы запрещено пользователю с `customer_user_accounts.contact_id IS NULL`.
- [ ] Warehouse Manager не может менять остатки в ServiceFlow.
- [ ] Техник не может согласовывать смету за клиента.
- [ ] Все переходы статусов описаны командами и условиями.
- [ ] Для сметы: `REJECTED` терминальна для версии, новая версия — новая запись `version + 1`; один `APPROVED` на заказ; после `APPROVED` смета неизменяема, изменение — новый заказ.
- [ ] Для запроса резервирования: `NEW/SENDING/RESERVED/PARTIAL/FAILED/TIMEOUT/RELEASED/CANCELLED`; повтор по `request_id` + `payload_hash`.
- [ ] Синхронизация: `ACCEPTED → WAITING_CUSTOMER` на первичное согласование; повторное открытие `CLOSED` создаёт новый заказ, старый `DELIVERED` терминален.
- [ ] `WAITING_PARTS → SCHEDULED` при `actual_start IS NULL`; `WAITING_PARTS → IN_PROGRESS` при `actual_start IS NOT NULL`; заявка возвращается в `IN_PROGRESS` после дополнительных деталей только если ремонт уже начинался, иначе остаётся `ACCEPTED`.
- [ ] Отмена сервисным центром до начала: заявка `ACCEPTED`/`WAITING_CUSTOMER` → `TRIAGED` (заказ `DRAFT`…`SCHEDULED` или `WAITING_PARTS` при `actual_start IS NULL`), Dispatcher; после начала: заявка `IN_PROGRESS`/`WAITING_PARTS` → `TRIAGED` (заказ `IN_PROGRESS`/`QUALITY_CHECK`/`REWORK`/`WAITING_PARTS` при `actual_start IS NOT NULL`), Manager.
- [ ] Клиентская отмена: `ACCEPTED`/`WAITING_CUSTOMER` → `CLOSED`; после согласования, но до `actual_start` (`APPROVED`/`WAITING_PARTS`/`SCHEDULED`) → `CLOSED`, подтверждает Dispatcher; `IN_PROGRESS`/`WAITING_PARTS` при `actual_start IS NOT NULL` → `CLOSED`, подтверждает Manager; `cancel_initiator=CUSTOMER`, `cancelled_by=Dispatcher/Manager` соответственно, причина и аудит обязательны.
- [ ] `COMPLETED` до `DELIVERED` отменяет только Manager: заказ → `CANCELLED`, заявка `RESOLVED` → `CLOSED`; `SYSTEM`-отмена использует системную учётку.
- [ ] При отмене `work_logs`/`consumed_parts` сохраняются, неиспользованные резервы освобождаются; после начала работ требуется Manager.
- [ ] Отмена, повторное открытие и отклонение сметы требуют причины/аудита.
- [ ] Архивирование использует `archived_at`/`archived_by`/`archive_reason`, не меняет бизнес-статус; архивный активный заказ остаётся в partial unique.
- [ ] Матрица согласована с API-контрактом.

### Out of scope

Реализация policy/handlers и UI-скрытие кнопок.

---

## M0-05 — Согласовать контракт интеграции с 1С и сценарии mock-сервиса

**Labels:** `type: docs`, `area: integration`, `milestone: M0`, `status: draft`
**Priority:** High
**Estimate:** 3–4 h
**Depends on:** M0-01, M0-02

### Контекст

1С — источник номенклатуры, остатков и резервирований. Нужен собственный HTTP/JSON-контракт и mock-сервис для автономной разработки и тестов. Реальная конфигурация 1С может отличаться; контракт нужно согласовать.

### Deliverables

- `docs/integration-1c.md` — endpoints, схемы запросов/ответов, коды ошибок, тайм-ауты.
- `docs/mock-1c-scenarios.md` — обязательные сценарии mock-сервиса.
- Решение по idempotency key и reconciliation.

### Acceptance criteria

- [ ] Описаны: каталог, остатки, резервирование, отмена резервирования, выдача, статус.
- [ ] Указаны `requestId`, `reservationId`, `sku`, `warehouseId`, количества и единицы.
- [ ] Описаны успешные ответы и ошибки: нет детали, недостаточно, тайм-аут, конфликт, повтор.
- [ ] Повтор запроса не создаёт второе резервирование.
- [ ] Определено поведение при недоступности 1С: outbox, retry, ручной повтор.
- [ ] Описан mock-сервис с тем же контрактом.
- [ ] Прямой доступ к БД 1С явно запрещён.

### Out of scope

Реализация HTTP-клиента, mock-сервиса и расширения 1С.

---

## M0-06 — Определить тестовую стратегию и обязательные CI-гейты

**Labels:** `type: docs`, `area: quality`, `milestone: M0`, `status: draft`
**Priority:** Medium
**Estimate:** 2–3 h
**Depends on:** M0-01, M0-03, M0-05

### Контекст

Проект должен с первого коммита иметь понятную тестовую пирамиду и CI без «выключенных ради зелёного» тестов. Нужно определить, что тестируется на каком уровне и какие проверки обязательны.

### Deliverables

- `docs/testing-strategy.md`: unit / integration / E2E / contract.
- Матрица покрытия ключевых сценариев.
- Список CI-гейтов и правила их отключения (запрещено для обязательных).

### Acceptance criteria

- [ ] Определены инструменты: xUnit, pytest, Vitest, Playwright.
- [ ] Integration-тесты используют отдельную БД, не dev-БД.
- [ ] Основной E2E покрывает путь «заявка → назначение → диагностика → смета → 1С mock → ремонт → закрытие» и не зависит от доступности RabbitMQ/Python Worker.
- [ ] Аналитика проверяется отдельным E2E/contract-тестом; её временная недоступность не валит основной ремонтный сценарий.
- [ ] Определены contract-тесты 1С против mock.
- [ ] CI-гейты: build, unit, integration, frontend lint/test/build, E2E, Docker build, secret scan.
- [ ] Зафиксировано: обязательный тест нельзя отключать для прохождения CI.
- [ ] Определены критерии flaky-тестов и политика повторов.

### Out of scope

Создание workflow-файлов и тестовых проектов.

---

## M0-07 — Подготовить план bootstrap solution и установки .NET 10 SDK

**Labels:** `type: docs`, `area: architecture`, `milestone: M0`, `status: draft`
**Priority:** Medium
**Estimate:** 1–2 h
**Depends on:** M0-01…M0-06

### Контекст

После утверждения документов нужен контролируемый технический старт. .NET SDK в текущем окружении отсутствует, поэтому установка — отдельный шаг. В Milestone 0 создаётся только план, без выполнения.

### Deliverables

- `docs/bootstrap-plan.md`: порядок создания solution, проектов, зависимостей, локальных инструментов.
- Требования к версиям: .NET 10 LTS, Node.js, PostgreSQL 18, RabbitMQ, Docker.
- Проверка, что установка SDK не затрагивает существующие проекты.

### Acceptance criteria

- [ ] Указан источник установки .NET 10 SDK и способ проверки (`dotnet --list-sdks`).
- [ ] Определён порядок создания проектов и ссылок между ними.
- [ ] Определены инструменты EF Core, форматтера, анализаторов.
- [ ] Указано, что bootstrap выполняется только после утверждения Milestone 0.
- [ ] План не содержит секретов и не требует публичного репозитория.
- [ ] Явно указано, что существующий Warehouse-проект не затрагивается.

### Out of scope

Установка SDK, `dotnet new`, Docker Compose, коммиты и push.

---

## M0-08 — Подготовить публикацию репозитория и перенос артефактов

**Labels:** `type: docs`, `area: architecture`, `milestone: M0`, `status: draft`
**Priority:** Medium
**Estimate:** 1–2 h
**Depends on:** M0-01…M0-07

### Контекст

После ревью документов создаётся `antojjbhhv-crypto/serviceflow-platform`. Нужен чек-лист, чтобы перенести утверждённые артефакты и issues без потери решений и без публикации лишнего.

### Deliverables

- Чек-лист создания репозитория: видимость, описание, topics, license, branch protection.
- Порядок переноса `docs/` и создания issues.
- Проверка, что в репозиторий не попадают секреты, локальные пути и временные файлы.

### Acceptance criteria

- [ ] Определены public/private и лицензия (решение пользователя).
- [ ] Создан `README.md` с описанием проекта и статусом Milestone 0.
- [ ] Перенесены ADR, ER-диаграмма и issue-черновики.
- [ ] Создан milestone и labels.
- [ ] Issues созданы со ссылками на ADR/ER.
- [ ] Включены branch protection и обязательные CI-проверки после появления workflow.
- [ ] Нет секретов, личных данных и абсолютных локальных путей Windows.
- [ ] Warehouse-репозиторий не затрагивается.

### Out of scope

Создание репозитория до утверждения документов; добавление кода приложения.

---

## Definition of Done для Milestone 0

- [ ] ADR-0001, ER-диаграмма, API-контракт, RBAC/статусы, контракт 1С и тестовая стратегия утверждены.
- [ ] Все открытые вопросы либо решены, либо имеют owner и срок.
- [ ] Репозиторий `serviceflow-platform` создан и содержит только утверждённые артефакты.
- [ ] Milestone `M0 — Architecture & Contracts` и issues созданы.
- [ ] Нет кода приложения, Docker Compose и установленного .NET SDK в рамках M0.
- [ ] Следующий шаг — Milestone 1 (Backend Foundation), начиная с установки .NET 10 SDK.