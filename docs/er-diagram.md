# ServiceFlow — ER-диаграмма и модель данных

- **Статус:** Proposed, rev 5.1 (учтено финальное ревью от 2026-12-10)
- **Дата:** 2026-12-10
- **База данных:** PostgreSQL 18
- **Смежность:** ADR-0001 (границы модулей, клиентская идентичность, филиалы, Identity, правила архивирования)

## 1. Принципы модели

1. **Timestamptz, UTC.** Все поля времени — `timestamptz`, значения хранятся в UTC. Отображение локализует UI по часовому поясу филиала.
2. **UUID идентификаторы** для доменных сущностей; суррогатные `bigint` — только для append-only журналов (`id` по возрастанию не используется доменом).
3. **Внешние идентификаторы 1С** — отдельные поля с уникальными индексами, не используемые как внутренние ключи.
4. **Статусы — конечные автоматы.** Переходы заданы таблицами в §6; доменный слой выполняет только разрешённые переходы по командам. Прямая запись произвольного статуса через API запрещена. Отмены, отказы и повторное открытие требуют причины.
5. **Клиентская идентичность.** Пользователь с ролью Customer привязан к конкретному клиенту и контактному лицу через `customer_user_accounts`; доступ к данным — только в рамках своего клиента (см. §5 и ADR B1).
6. **Инвариант одного активного заказа.** На одну заявку — не более одного «живого» ремонтного заказа (partial unique в §4).
7. **1С — источник складской истины.** Остатки и резервы — только снимки. Резервирование идемпотентно на уровне запроса (`part_reservation_requests.request_id` + `payload_hash`), строки запроса — в `part_reservation_items` со ссылкой `reservation_request_id`.
8. **Аудит — append-only.** `audit_logs` не редактируется и не удаляется через приложение.
9. **Учётные записи — ASP.NET Core Identity, ключи Guid.** `users`, `roles`, `user_roles` сопоставлены с `IdentityUser<Guid>`, `IdentityRole<Guid>`, `IdentityUserRole<Guid>`; claims/logins/tokens используют `Guid` в generic-конфигурации. Ответственность за логины, внешние входы, токены и блокировки несут штатные Identity-таблицы (`user_logins`, `user_tokens`, `user_claims`, `role_claims`), см. ADR B5.
10. **Изоляция по филиалам** — через атрибут и явную таблицу доступа; домашний и исполняющий филиал — разные понятия (см. §5 и ADR B4).
11. **Архивирование и сроки хранения** — §8; жёсткое удаление доменных данных запрещено.
12. **Миграции** — EF Core migrations, применяются контролируемо при первом запуске; удаление основного volume PostgreSQL при обычном перезапуске запрещено.

## 2. ER-диаграмма

```mermaid
erDiagram
    BRANCHES {
        uuid id PK
        text code UK
        text name
        text display_timezone
        boolean is_active
        timestamptz created_at
    }

    USERS {
        uuid id PK
        uuid branch_id FK
        text email UK
        text normalized_email UK
        text user_name UK
        text normalized_user_name UK
        text phone_number
        text password_hash
        boolean email_confirmed
        boolean phone_number_confirmed
        boolean two_factor_enabled
        boolean lockout_enabled
        timestamptz lockout_end_utc
        integer access_failed_count
        text security_stamp
        text concurrency_stamp
        text full_name
        text status
        timestamptz created_at
        timestamptz updated_at
    }

    ROLES {
        uuid id PK
        text code UK
        text name
        text normalized_name UK
        text concurrency_stamp
    }

    USER_ROLES {
        uuid user_id PK
        uuid role_id PK
    }

    USER_CLAIMS {
        uuid id PK
        uuid user_id FK
        text claim_type
        text claim_value
    }

    ROLE_CLAIMS {
        uuid id PK
        uuid role_id FK
        text claim_type
        text claim_value
    }

    USER_LOGINS {
        text login_provider PK
        text provider_key PK
        uuid user_id FK
        text provider_display_name
    }

    USER_TOKENS {
        uuid user_id PK
        text login_provider PK
        text name PK
        text value
    }

    USER_BRANCH_ACCESS {
        uuid user_id PK
        uuid branch_id PK
        text access_scope
        timestamptz granted_at
    }

    CUSTOMERS {
        uuid id PK
        uuid branch_id FK
        text kind
        text name
        text phone
        text email
        text address
        text status
        timestamptz archived_at
        uuid archived_by FK
        text archive_reason
        timestamptz created_at
    }

    CUSTOMER_CONTACTS {
        uuid id PK
        uuid customer_id FK
        text full_name
        text position
        text phone
        text email
        boolean is_primary
        text status
        timestamptz created_at
    }

    CUSTOMER_USER_ACCOUNTS {
        uuid user_id PK
        uuid customer_id FK
        uuid contact_id FK
        text status
        timestamptz created_at
    }

    EQUIPMENT_CATEGORIES {
        uuid id PK
        uuid parent_id FK
        text code
        text name
    }

    EQUIPMENT_MODELS {
        uuid id PK
        uuid category_id FK
        text manufacturer
        text model_name
        jsonb specifications
    }

    ASSETS {
        uuid id PK
        uuid customer_id FK
        uuid model_id FK
        text inventory_number UK
        text serial_number
        date purchased_at
        date warranty_until
        text location
        jsonb specs
        text status
        timestamptz archived_at
        uuid archived_by FK
        text archive_reason
        timestamptz created_at
    }

    SERVICE_REQUESTS {
        uuid id PK
        uuid branch_id FK
        uuid customer_id FK
        uuid customer_contact_id FK
        uuid asset_id FK
        uuid created_by FK
        uuid assigned_dispatcher_id FK
        text number UK
        text description
        text fault_category
        text priority
        text status
        text reopened_reason
        timestamptz opened_at
        timestamptz closed_at
        text closed_reason
        timestamptz archived_at
        uuid archived_by FK
        text archive_reason
        timestamptz created_at
        timestamptz updated_at
    }

    WORK_ORDERS {
        uuid id PK
        uuid request_id FK
        uuid technician_id FK
        text number UK
        text status
        timestamptz planned_start
        timestamptz planned_end
        timestamptz actual_start
        timestamptz actual_end
        text diagnosis_summary
        text result_summary
        date warranty_until
        text cancel_reason
        text cancel_reason_code
        text cancel_initiator
        uuid cancelled_by FK
        timestamptz cancelled_at
        text reject_reason
        text rework_reason
        timestamptz archived_at
        uuid archived_by FK
        text archive_reason
        timestamptz created_at
        timestamptz updated_at
    }

    DIAGNOSTICS {
        uuid id PK
        uuid work_order_id FK
        uuid author_id FK
        text fault_category
        text conclusion
        text complexity
        numeric estimated_hours
        boolean is_final
        timestamptz created_at
    }

    REPAIR_TASKS {
        uuid id PK
        uuid work_order_id FK
        text description
        numeric planned_hours
        numeric actual_hours
        text status
        timestamptz created_at
    }

    WORK_LOGS {
        uuid id PK
        uuid work_order_id FK
        uuid technician_id FK
        timestamptz started_at
        timestamptz ended_at
        integer minutes
        text comment
    }

    ESTIMATES {
        uuid id PK
        uuid work_order_id FK
        integer version
        text status
        numeric labor_total
        numeric parts_total
        numeric extra_total
        numeric total
        char currency
        uuid approved_by FK
        timestamptz approved_at
        text rejection_reason
        date valid_until
        timestamptz created_at
    }

    ESTIMATE_ITEMS {
        uuid id PK
        uuid estimate_id FK
        text kind
        text description
        uuid part_id FK
        numeric quantity
        numeric unit_price
        numeric line_total
    }

    APPOINTMENTS {
        uuid id PK
        uuid work_order_id FK
        uuid technician_id FK
        timestamptz starts_at
        timestamptz ends_at
        text status
        text note
    }

    PARTS {
        uuid id PK
        text sku UK
        text name
        text unit
        text manufacturer
        text external_1c_id UK
        boolean is_active
        timestamptz updated_at
    }

    PART_STOCK_SNAPSHOTS {
        uuid id PK
        uuid part_id FK
        text warehouse_external_id
        numeric quantity_available
        timestamptz captured_at
        text source
    }

    PART_RESERVATION_REQUESTS {
        uuid id PK
        uuid work_order_id FK
        text request_id UK
        text payload_hash
        text warehouse_external_id
        text status
        text external_reservation_id UK
        integer attempts
        text error_code
        timestamptz requested_at
        timestamptz confirmed_at
        timestamptz released_at
        timestamptz created_at
    }

    PART_RESERVATION_ITEMS {
        uuid id PK
        uuid reservation_request_id FK
        uuid part_id FK
        numeric quantity
        numeric reserved_quantity
        text status
        text error_code
    }

    CONSUMED_PARTS {
        uuid id PK
        uuid work_order_id FK
        uuid part_id FK
        uuid reservation_item_id FK
        numeric quantity
        numeric unit_price
        timestamptz consumed_at
        uuid recorded_by FK
    }

    ATTACHMENTS {
        uuid id PK
        text entity_type
        uuid entity_id
        text file_name
        text content_type
        integer size_bytes
        text storage_key
        uuid uploaded_by FK
        timestamptz created_at
    }

    NOTIFICATIONS {
        uuid id PK
        uuid user_id FK
        text type
        text title
        text body
        text entity_type
        uuid entity_id
        timestamptz read_at
        timestamptz created_at
    }

    AUDIT_LOGS {
        bigint id PK
        uuid actor_user_id FK
        text action
        text entity_type
        uuid entity_id
        text request_id
        jsonb payload
        timestamptz created_at
    }

    INTEGRATION_OUTBOX {
        uuid id PK
        text aggregate_type
        uuid aggregate_id
        text event_type
        jsonb payload
        text idempotency_key UK
        text status
        integer attempts
        timestamptz next_attempt_at
        text last_error
        timestamptz created_at
        timestamptz processed_at
    }

    INTEGRATION_INBOX {
        uuid id PK
        text source
        text external_id
        jsonb payload
        text status
        timestamptz received_at
        timestamptz processed_at
        text error
    }

    INTEGRATION_INBOX_KEYS {
        text source PK
        text external_id PK
        text payload_hash
        timestamptz first_seen_at
        timestamptz last_seen_at
    }

    INTEGRATION_LOGS {
        bigint id PK
        text direction
        text correlation_id
        text request_id
        text endpoint
        integer http_status
        integer duration_ms
        boolean success
        text error_code
        text message
        timestamptz created_at
    }

    BRANCHES ||--o{ USERS : employs
    BRANCHES ||--o{ USER_BRANCH_ACCESS : grants
    BRANCHES ||--o{ CUSTOMERS : serves
    BRANCHES ||--o{ SERVICE_REQUESTS : executes
    USERS ||--o{ USER_ROLES : has
    ROLES ||--o{ USER_ROLES : grants
    USERS ||--o{ USER_BRANCH_ACCESS : scoped
    USERS ||--o{ USER_CLAIMS : has
    ROLES ||--o{ ROLE_CLAIMS : has
    USERS ||--o{ USER_LOGINS : has
    USERS ||--o{ USER_TOKENS : has
    USERS ||--o| CUSTOMER_USER_ACCOUNTS : owns
    CUSTOMERS ||--o{ CUSTOMER_USER_ACCOUNTS : memberships
    CUSTOMER_CONTACTS o|--o| CUSTOMER_USER_ACCOUNTS : linked
    CUSTOMERS ||--o{ CUSTOMER_CONTACTS : has
    CUSTOMERS ||--o{ ASSETS : owns
    CUSTOMERS ||--o{ SERVICE_REQUESTS : opens
    CUSTOMER_CONTACTS ||--o{ SERVICE_REQUESTS : submits
    ASSETS ||--o{ SERVICE_REQUESTS : subject
    USERS ||--o{ SERVICE_REQUESTS : creates
    USERS ||--o{ SERVICE_REQUESTS : dispatches
    SERVICE_REQUESTS ||--o{ WORK_ORDERS : produces
    USERS ||--o{ WORK_ORDERS : technicians
    USERS ||--o{ WORK_ORDERS : cancels
    USERS ||--o{ CUSTOMERS : archives
    USERS ||--o{ ASSETS : archives
    USERS ||--o{ SERVICE_REQUESTS : archives
    USERS ||--o{ WORK_ORDERS : archives
    WORK_ORDERS ||--o{ DIAGNOSTICS : has
    USERS ||--o{ DIAGNOSTICS : authors
    WORK_ORDERS ||--o{ REPAIR_TASKS : contains
    WORK_ORDERS ||--o{ WORK_LOGS : logs
    USERS ||--o{ WORK_LOGS : records
    WORK_ORDERS ||--o{ ESTIMATES : versions
    USERS ||--o{ ESTIMATES : approves
    ESTIMATES ||--|{ ESTIMATE_ITEMS : contains
    PARTS ||--o{ ESTIMATE_ITEMS : prices
    WORK_ORDERS ||--o{ APPOINTMENTS : schedules
    USERS ||--o{ APPOINTMENTS : assigned
    WORK_ORDERS ||--o{ PART_RESERVATION_REQUESTS : requests
    PART_RESERVATION_REQUESTS ||--|{ PART_RESERVATION_ITEMS : contains
    PARTS ||--o{ PART_RESERVATION_ITEMS : reserves
    PART_RESERVATION_ITEMS ||--o{ CONSUMED_PARTS : fulfills
    WORK_ORDERS ||--o{ CONSUMED_PARTS : consumes
    PARTS ||--o{ CONSUMED_PARTS : used
    PARTS ||--o{ PART_STOCK_SNAPSHOTS : snapshots
    USERS ||--o{ NOTIFICATIONS : receives
    USERS ||--o{ ATTACHMENTS : uploads
    USERS ||--o{ AUDIT_LOGS : acts
    EQUIPMENT_CATEGORIES ||--o{ EQUIPMENT_CATEGORIES : parent_of
    EQUIPMENT_CATEGORIES ||--o{ EQUIPMENT_MODELS : classifies
    EQUIPMENT_MODELS ||--o{ ASSETS : defines
```

## 3. Назначение таблиц

| Таблица | Назначение | Ключевые замечания |
| --- | --- | --- |
| `branches` | Филиалы сервисного центра | `display_timezone` для отображения и SLA; статус |
| `users` | Учётные записи (`IdentityUser<Guid>`) | `user_name`, `normalized_user_name`, `phone_number`, email_confirmed, lockout_*; claims/logins/tokens — отдельно |
| `roles` / `user_roles` | RBAC (IdentityRole / IdentityUserRole) | `code`, `normalized_name` уникальны |
| `user_claims` / `role_claims` | Claims Identity | расширение прав на уровне пользователя/роли |
| `user_logins` / `user_tokens` | Внешние входы и токены Identity | для внешних провайдеров и восстановления доступа |
| `user_branch_access` | Доступ сотрудника к филиалам | многие-ко-многим; глобальные роли видят все филиалы |
| `customers` | Клиенты | `kind`: person/company; домашний филиал |
| `customer_contacts` | Контактные лица клиента | partial unique одного primary-контакта |
| `customer_user_accounts` | Привязка логина к клиенту и контактному лицу | пользователь Customer — член конкретного клиента |
| `equipment_categories` / `equipment_models` | Справочник техники | UNIQUE(manufacturer, model_name) |
| `assets` | Единицы оборудования | `inventory_number` уникален |
| `service_requests` | Заявки | `branch_id` — исполняющий филиал; `customer_contact_id` — податель |
| `work_orders` | Ремонтные заказы | статус-машина с CANCELLED/REJECTED и причинами; отмена фиксирует инициатора, код причины, автора и время |
| `diagnostics` | Протоколы диагностики | не более одной `is_final=true` на заказ |
| `repair_tasks` / `work_logs` | Работы и учёт времени | `minutes` согласовано с интервалом |
| `estimates` / `estimate_items` | Сметы и позиции | версии; один APPROVED на заказ; `approved_by` FK users |
| `appointments` | Назначения и расписание | защита от пересечений одного техника |
| `parts` | Справочник запчастей (синхрон из 1С) | `external_1c_id` уникален |
| `part_stock_snapshots` | Снимки остатков из 1С | индекс по детали+складу для «последнего снимка» |
| `part_reservation_requests` | Запросы на резервирование | идемпотентность по `request_id` + `payload_hash` |
| `part_reservation_items` | Строки запроса резервирования | `reservation_request_id` → `part_reservation_requests.id`; UNIQUE(reservation_request_id, part_id) |
| `consumed_parts` | Использованные детали | `reservation_item_id` связывает с запросом |
| `attachments` | Вложения | полиморфные `entity_type`/`entity_id` |
| `notifications` | Уведомления | отображение событий, не источник истины |
| `audit_logs` | Журнал действий | append-only, содержит `request_id` |
| `integration_outbox` | Исходящие сообщения | transactional outbox, идемпотентный ключ |
| `integration_inbox` | Полученные ответы | дедупликация по `(source, external_id)` |
| `integration_inbox_keys` | Долговременные ключи дедупликации Inbox | PK `(source, external_id)`, `payload_hash`; переживают очистку payload |
| `integration_logs` | Журнал обмена | статусы, таймауты, длительность |

## 4. Ограничения и индексы

### 4.1. Уникальность

- `users.email`, `users.normalized_email`, `users.user_name`, `users.normalized_user_name`, `roles.code`, `roles.normalized_name`, `branches.code` — unique.
- `assets.inventory_number` — unique.
- `parts.sku`, `parts.external_1c_id` — unique.
- `service_requests.number`, `work_orders.number` — unique.
- `ESTIMATES` — UNIQUE `(work_order_id, version)`.
- `EQUIPMENT_MODELS` — UNIQUE `(manufacturer, model_name)`.
- `PART_RESERVATION_ITEMS` — UNIQUE `(reservation_request_id, part_id)`.
- `INTEGRATION_INBOX` — UNIQUE `(source, external_id)`.
- `INTEGRATION_OUTBOX.idempotency_key` — unique.
- `customer_user_accounts` — UNIQUE `(customer_id, user_id)` и UNIQUE `(contact_id)` (контакт — не более одной учётки).
- `customer_contacts` — UNIQUE `(customer_id, id)` — цель составного FK.
- `assets` — UNIQUE `(customer_id, id)` — цель составного FK.

### 4.2. Partial unique (по условию)

- `estimates` по `(work_order_id) WHERE status='APPROVED'` — одна утверждённая смета на заказ.
- `work_orders` по `(request_id) WHERE status IN ('DRAFT','DIAGNOSIS','AWAITING_APPROVAL','APPROVED','WAITING_PARTS','SCHEDULED','IN_PROGRESS','QUALITY_CHECK','REWORK','COMPLETED')` — один активный заказ на заявку.
- `customer_contacts` по `(customer_id) WHERE is_primary=true` — один основной контакт клиента.
- `diagnostics` по `(work_order_id) WHERE is_final=true` — одна утверждённая диагностика на заказ.

### 4.3. Индексы для поиска

- `service_requests (status, priority)`, `(branch_id, status)`, `(opened_at)`, `(asset_id)`, `(customer_id)`, `(customer_contact_id)`.
- `work_orders (technician_id, status)`, `(request_id)`, `(planned_start, planned_end)`.
- `assets (customer_id)`, `(model_id)`.
- `part_reservation_requests (work_order_id)`, `(status)`; `part_reservation_items (reservation_request_id)`, `(part_id)`.
- `part_stock_snapshots (part_id, warehouse_external_id, captured_at DESC)`.
- `user_branch_access (branch_id)`.
- `audit_logs (entity_type, entity_id)`, `(actor_user_id)`, `(created_at)`.
- `integration_outbox (status, next_attempt_at)`.
- `integration_logs (created_at)`.

### 4.4. Проверочные ограничения и межтабличные инварианты

- статусы заявок, заказов, смет и резервов — check по перечислениям (§6);
- `priority IN ('Low','Normal','High','Critical')`;
- `WORK_ORDERS`: CHECK `cancel_initiator IN ('SERVICE_CENTER','CUSTOMER','SYSTEM')`; CHECK `(status = 'CANCELLED') = (cancelled_at IS NOT NULL AND cancelled_by IS NOT NULL AND cancel_initiator IS NOT NULL AND cancel_reason_code IS NOT NULL AND cancel_reason IS NOT NULL)`; CHECK `status <> 'CANCELLED' OR cancel_reason_code IN ('DUPLICATE','NOT_REPAIRABLE','CUSTOMER_DECLINED','PARTS_UNAVAILABLE','OTHER')`; CHECK `status = 'CANCELLED' OR (cancelled_at IS NULL AND cancelled_by IS NULL AND cancel_initiator IS NULL AND cancel_reason_code IS NULL AND cancel_reason IS NULL)`;
- денежные поля — `numeric(18,2)`, `>= 0`; правила округления — ADR §2.3;
- quantity — `numeric(18,4)`, `> 0`; `minutes` — целое, `>= 0`;
- `WORK_LOGS`: CHECK `ended_at >= started_at` и CHECK `minutes = floor(extract(epoch FROM (ended_at - started_at)) / 60)`;
- `APPOINTMENTS`: CHECK `ends_at > starts_at`; защита от пересечения активных назначений — `EXCLUDE USING gist (technician_id WITH =, tstzrange(starts_at, ends_at) WITH &&) WHERE (status IN ('PLANNED','CONFIRMED'))` (требует расширения `btree_gist`);
- `DIAGNOSTICS.is_final=true` — завершённая и утверждённая диагностика; не более одной на заказ; после фиксации запись read-only;
- `currency` — `CHAR(3)` (ISO-4217), CHECK валидных кодов;
- `part_reservation_requests.request_id` — unique; повтор с тем же `request_id` разрешён только при совпадении `payload_hash`; при другом составе/количествах — 409 и новый `request_id`;
- `part_reservation_items.reservation_request_id` — FK на `part_reservation_requests.id`;
- `customer_contacts` и `assets` имеют UNIQUE `(customer_id, id)` — цели составных FK;
- `service_requests (customer_id, customer_contact_id) → customer_contacts(customer_id, id)` — контакт принадлежит клиенту (при `contact_id IS NULL` FK не проверяется, MATCH SIMPLE);
- `service_requests (customer_id, asset_id) → assets(customer_id, id)` — оборудование принадлежит клиенту;
- `customer_user_accounts (customer_id, contact_id) → customer_contacts(customer_id, id)` — контакт учётной записи принадлежит клиенту;
- `consumed_parts.reservation_item_id` — если задан, то цепочка обязана принадлежать тому же заказу и детали: `reservation_item.request.work_order_id = consumed_parts.work_order_id` и `reservation_item.part_id = consumed_parts.part_id` (доменный инвариант + тест; SQL-проверка через триггер при необходимости).

## 5. Клиентская идентичность, филиалы и ключевые понятия

### 5.1. Клиентская идентичность (B1)

- `customer_user_accounts.user_id` — PK/FK: одна учётная запись имеет не более одной клиентской привязки; кардинальность `users ||--o|`.
- `contact_id` — nullable и UNIQUE: контакт может отсутствовать; если задан — одна учётка на контакт; кардинальность `customer_contacts o|--o|`.
- `customer_user_accounts` связан с клиентом; UNIQUE `(customer_id, user_id)`.
- Целостность на уровне БД:
  - `customer_contacts` — UNIQUE `(customer_id, id)`;
  - `assets` — UNIQUE `(customer_id, id)`;
  - `customer_user_accounts (customer_id, contact_id) → customer_contacts(customer_id, id)`;
  - `service_requests (customer_id, customer_contact_id) → customer_contacts(customer_id, id)`;
  - `service_requests (customer_id, asset_id) → assets(customer_id, id)`.
- Доменные инварианты:
  - контакт и оборудование принадлежат тому же клиенту, что и заявка;
  - пользователь Customer видит только данные своего клиента;
  - Customer создаёт заявку только при membership в `customer_user_accounts` для указанного `customer_id`; проверка на сервере;
  - согласование сметы (`estimates.approved_by`) и действия клиента выполняются от имени контактного лица, авторизованного через RBAC и проверку членства в клиенте, только при `customer_user_accounts.contact_id IS NOT NULL`;
  - составные FK защищают целостность владения, но не заменяют серверную проверку доступа.

### 5.2. Филиальная изоляция (B4)

Решено: домашний и исполняющий филиал — разные понятия.

- `customers.branch_id` — домашний/обслуживающий филиал клиента.
- `service_requests.branch_id` — исполняющий филиал; при создании по умолчанию совпадает с филиалом клиента, но может отличаться.
- `users.branch_id` — основной филиал сотрудника; доступ к дополнительным филиалам — через `user_branch_access`.
- Глобальные роли (Administrator, Manager; по настройке Dispatcher) не ограничены филиалом.
- Сотрудник видит заявки/заказы только в своих филиалах; техник — только назначенные ему.
- Клиент может инициировать заявку в другом филиале, если это разрешено настройкой; данные клиента при этом остаются в его домашнем филиале.
- Проверка доступа всегда на сервере, а не только скрытием UI.

## 6. Конечные автоматы статусов

### 6.1. `service_requests`

| Откуда | Куда | Условие | Кто |
| --- | --- | --- | --- |
| NEW | TRIAGED | заявка взята в работу диспетчером | Dispatcher |
| TRIAGED | ACCEPTED | создан ремонтный заказ и назначен техник | Dispatcher / system |
| TRIAGED | REJECTED | обоснованный отказ (причина фиксируется в аудите) | Dispatcher |
| ACCEPTED | WAITING_CUSTOMER | заказ в `AWAITING_APPROVAL`, первичное согласование сметы | system |
| ACCEPTED | IN_PROGRESS | заказ перешёл в работу | system |
| ACCEPTED | TRIAGED | заказ отменён сервисным центром до начала работ, `cancel_reason` | Dispatcher |
| ACCEPTED | CLOSED | клиентская отмена до начала (заказ `DRAFT`…`SCHEDULED` или `WAITING_PARTS` при `actual_start IS NULL`), `closed_reason` | Dispatcher |
| WAITING_CUSTOMER | TRIAGED | заказ отменён сервисным центром при согласовании, `cancel_reason` | Dispatcher |
| WAITING_PARTS | TRIAGED | заказ отменён после начала (`actual_start IS NOT NULL`), подтверждение Manager | Manager |
| WAITING_PARTS | CLOSED | клиентская отмена после начала (`actual_start IS NOT NULL`), подтверждена Manager, `closed_reason` | Manager |
| IN_PROGRESS | TRIAGED | отмена после начала работ с подтверждением Manager; трудозатраты и детали сохранены | Manager |
| IN_PROGRESS | CLOSED | клиентская отмена после начала, подтверждена Manager, `closed_reason` | Manager |
| WAITING_CUSTOMER | ACCEPTED | смета согласована, ремонт ещё не начат | system / Customer |
| WAITING_CUSTOMER | IN_PROGRESS | клиент ответил, ремонт уже идёт | system / Customer |
| WAITING_CUSTOMER | CLOSED | клиент окончательно отказался, обязателен `closed_reason` | Customer / Dispatcher |
| IN_PROGRESS | WAITING_CUSTOMER | ожидание решения клиента | system |
| IN_PROGRESS | WAITING_PARTS | ожидание запчастей | system |
| WAITING_PARTS | IN_PROGRESS | запчасти получены | system |
| IN_PROGRESS | RESOLVED | заказ завершён или выдан | system / Dispatcher |
| RESOLVED | CLOSED | заявка закрыта, история зафиксирована | Dispatcher / system |
| CLOSED | TRIAGED | контролируемое повторное открытие, `reopened_reason`, создаётся новый заказ | Dispatcher + права |

Повторное открытие `CLOSED` не возвращает старый заказ: он остаётся `DELIVERED`, а для заявки создаётся новый ремонтный заказ.

### 6.2. `work_orders`

| Откуда | Куда | Условие | Кто |
| --- | --- | --- | --- |
| DRAFT | DIAGNOSIS | заказ принят в работу | Dispatcher |
| DIAGNOSIS | AWAITING_APPROVAL | диагностика завершена (`is_final`) | Technician |
| DIAGNOSIS | CANCELLED | отменён (допустимо только до сметы), причина | Dispatcher |
| AWAITING_APPROVAL | APPROVED | смета согласована клиентом | Customer |
| AWAITING_APPROVAL | REJECTED | клиент окончательно отказался от ремонта, `reject_reason` | Customer |
| AWAITING_APPROVAL | CANCELLED | отмена сервисным центром, причина | Dispatcher |
| APPROVED | WAITING_PARTS | нужны запчасти | system |
| APPROVED | SCHEDULED | запчасти есть, планируется выполнение | Dispatcher |
| WAITING_PARTS | SCHEDULED | запчасти получены; `actual_start IS NULL` — ремонт ещё не начат | system |
| WAITING_PARTS | IN_PROGRESS | запчасти получены; `actual_start IS NOT NULL` — ремонт возобновляется | system |
| SCHEDULED | IN_PROGRESS | ремонт начат | Technician |
| IN_PROGRESS | WAITING_PARTS | обнаружены доп. детали | system |
| IN_PROGRESS | QUALITY_CHECK | работы завершены | Technician |
| QUALITY_CHECK | COMPLETED | проверка пройдена | Manager |
| QUALITY_CHECK | REWORK | проверка не пройдена, `rework_reason` | Manager |
| REWORK | IN_PROGRESS | исправление начато | system |
| COMPLETED | DELIVERED | выдан клиенту, стартует гарантия | Dispatcher / warehouse |
| *любое активное* | CANCELLED | отдельная операция, обязательна причина | по праву роли |

`REJECTED` — терминальное состояние этого заказа: клиент окончательно отказался от ремонта. Если клиент хочет изменить смету, заказ остаётся в `AWAITING_APPROVAL`, а новая версия сметы создаётся отдельной записью. `COMPLETED` ещё не выдан клиенту и остаётся активным до `DELIVERED`; поэтому он входит в partial unique активного заказа. `CANCELLED` требует `cancel_initiator` (`SERVICE_CENTER` / `CUSTOMER` / `SYSTEM`), `cancel_reason_code`, `cancel_reason`; отмена после начала работ — только с подтверждением Manager. `DELIVERED` и `CANCELLED` — терминальные.

### 6.3. Синхронизация заявки и заказа

- Создание и назначение заказа → заявка `TRIAGED → ACCEPTED`.
- Заказ `DIAGNOSIS` → заявка остаётся `ACCEPTED`.
- Заказ `AWAITING_APPROVAL` → заявка `ACCEPTED → WAITING_CUSTOMER` (первичное согласование сметы).
- Смета `APPROVED`:
  - ремонт ещё не начат → заявка `WAITING_CUSTOMER → ACCEPTED`;
  - ремонт уже идёт → заявка `WAITING_CUSTOMER → IN_PROGRESS`.
- Смета `REJECTED`, клиент просит новую версию → заявка остаётся `WAITING_CUSTOMER`, заказ — `AWAITING_APPROVAL`; новая версия сметы создаётся отдельной записью.
- Клиент окончательно отказался → заказ `REJECTED`, заявка `WAITING_CUSTOMER → CLOSED` с `closed_reason`.
- Заказ `WAITING_PARTS`:
  - до начала (`actual_start IS NULL`) → заявка остаётся `ACCEPTED`; после поставки заказ → `SCHEDULED`;
  - после начала (`actual_start IS NOT NULL`) → заявка `IN_PROGRESS → WAITING_PARTS`; после поставки заказ → `IN_PROGRESS`.
- Заказ `SCHEDULED` → заявка `ACCEPTED` (до начала ремонта).
- Заказ `IN_PROGRESS` → заявка `ACCEPTED → IN_PROGRESS`.
- Заказ `COMPLETED`/`DELIVERED` → заявка `IN_PROGRESS → RESOLVED`; после выдачи и фиксации истории → `CLOSED`.
- Заказ `CANCELLED`: сервисный центр до начала работ → заявка `TRIAGED`; после начала — `TRIAGED` только с подтверждением Manager; клиентская отмена → `CLOSED` с `closed_reason`. `work_logs` и `consumed_parts` сохраняются, неиспользованные резервы освобождаются (см. §6.6).
- Все расхождения статусов между заявкой и заказом запрещены и проверяются доменным слоем после каждой команды.

### 6.4. `estimates`

| Откуда | Куда | Условие | Кто |
| --- | --- | --- | --- |
| DRAFT | PENDING_APPROVAL | смета сформирована и отправлена клиенту | Technician / Dispatcher |
| PENDING_APPROVAL | APPROVED | согласована, фиксируются `approved_by`, `approved_at` | Customer (уполномоченный контакт) |
| PENDING_APPROVAL | REJECTED | отклонена, `rejection_reason`; версия терминальна | Customer |

`REJECTED` — терминальное состояние версии сметы. Новая версия создаётся только до утверждения (для `DRAFT`/`REJECTED`) новой записью с `version + 1`; старая остаётся `REJECTED`. `UNIQUE (work_order_id, version)`. После `APPROVED` смета неизменяема: в v1 изменение стоимости/состава не поддерживается, требуется отмена заказа и новый заказ; `SUPERSEDED` не вводится. Одна утверждённая смета на заказ (`partial unique`). Денежные поля и позиции не редактируются после APPROVED.

### 6.5. `part_reservation_requests` / `part_reservation_items`

Статусы запроса: `NEW → SENDING → (RESERVED | PARTIAL | FAILED | TIMEOUT)`; после `RESERVED`/`PARTIAL` возможен `RELEASED` (отмена/выдача) и `CANCELLED`. Повтор при `FAILED`/`TIMEOUT` — тот же `request_id` и совпадающий `payload_hash` (идемпотентно, без дублей).

### 6.6. Отмена заказа и возврат заявки (B8)

`cancel_initiator`: `SERVICE_CENTER` / `CUSTOMER` / `SYSTEM`; `cancel_reason_code`: `DUPLICATE`, `NOT_REPAIRABLE`, `CUSTOMER_DECLINED`, `PARTS_UNAVAILABLE`, `OTHER`; `cancel_reason` — свободный текст; `cancelled_by` и `cancelled_at` — автор и время.

| Ситуация | Заказ | Заявка | Переназначение | Трудозатраты и детали | Резервы |
| --- | --- | --- | --- | --- | --- |
| Отмена сервисным центром до начала (`DRAFT`…`SCHEDULED`; `WAITING_PARTS` при `actual_start IS NULL`) | `CANCELLED` | `ACCEPTED`/`WAITING_CUSTOMER` → `TRIAGED` | Да, новый заказ | `work_logs`/`consumed_parts` отсутствуют | Все неиспользованные → `RELEASED` |
| Отмена после начала (`IN_PROGRESS`/`QUALITY_CHECK`/`REWORK`; `WAITING_PARTS` при `actual_start IS NOT NULL`) только Manager | `CANCELLED` | `IN_PROGRESS`/`WAITING_PARTS` → `TRIAGED` | Да, новый заказ | Сохраняются на старом заказе; не удаляются и не переносятся | Неиспользованные → `RELEASED`; использованные остаются |
| Клиент окончательно отказался на `AWAITING_APPROVAL` | `REJECTED` | `WAITING_CUSTOMER` → `CLOSED` + `closed_reason` | Нет | Сохраняются, если были | Неиспользованные → `RELEASED` |
| Клиент отменяет после согласования, но до начала (`APPROVED`/`WAITING_PARTS`/`SCHEDULED`, `actual_start IS NULL`; причина обязательна) | `CANCELLED` (`CUSTOMER`; подтверждает Dispatcher) | `ACCEPTED` → `CLOSED` + `closed_reason` | Нет | Фактических записей нет | Неиспользованные → `RELEASED` |
| Клиент отменяет после начала (`IN_PROGRESS`/`WAITING_PARTS`, `actual_start IS NOT NULL`) | `CANCELLED` (`CUSTOMER`; подтверждает Manager) | `IN_PROGRESS`/`WAITING_PARTS` → `CLOSED` + `closed_reason` | Нет автоматически | Сохраняются для стоимости/истории | Неиспользованные → `RELEASED` |
| `COMPLETED` до `DELIVERED`, только Manager | `CANCELLED` | `RESOLVED` → `CLOSED` + `closed_reason` | Нет | Сохраняются | Неиспользованные → `RELEASED` |
| Системная отмена/дубликат | `CANCELLED` (`SYSTEM`) | соответствующий активный → `TRIAGED` | Да | Нет | Все неиспользованные → `RELEASED` |

Правила:

- `work_logs` и `consumed_parts` не удаляются и не переносятся в новый заказ; старый заказ остаётся источником фактических работ и стоимости.
- Новый заказ по той же заявке создаётся только после `TRIAGED`; история старого заказа сохраняется.
- `part_reservation_requests` при отмене переводятся в `RELEASED`; уже списанные `consumed_parts` не возвращаются автоматически.
- `cancel_initiator` — кто инициировал; `cancelled_by` — кто подтвердил/выполнил. Для клиентской отмены после согласования до `actual_start`: `cancel_initiator=CUSTOMER`, `cancelled_by=Dispatcher`; после начала: `cancel_initiator=CUSTOMER`, `cancelled_by=Manager`; клиент, запросивший отмену, фиксируется в `audit_logs` (`WORK_ORDER_CANCEL_REQUESTED`).
- `SYSTEM`-отмена использует выделенную системную учётную запись в `cancelled_by` (не NULL).
- Отмена после начала работ требует подтверждения Manager и причины; все действия аудируются.

## 7. Резервирование и идемпотентность (B2)

- `part_reservation_requests.request_id` — текстовый внешний идемпотентный ключ, уникален; не является FK.
- `part_reservation_requests.payload_hash` — SHA-256 канонизированного JSON (стабильный порядок ключей и точность количеств).
- `part_reservation_items.reservation_request_id` — UUID FK на `part_reservation_requests.id`; UNIQUE `(reservation_request_id, part_id)`.
- Повтор с тем же `request_id` разрешён только при совпадении `payload_hash`; при другом составе/количествах — 409 и новый `request_id`.
- Тайм-аут после возможного успеха: повтор идемпотентен на стороне ServiceFlow и 1С (1С хранит обработанные `requestId`).
- `consumed_parts.reservation_item_id` привязан к строке запроса; гарантируется принадлежность тому же заказу и детали.

## 8. Архивирование и сроки хранения

Общее правило: **доменные данные не удаляются жёстко без контролируемой операции**. Удаление заменяется мягким удалением/архивированием, затем физической выгрузкой при необходимости.

| Объект | Поведение |
| --- | --- |
| Клиенты, оборудование, заявки, заказы | `archived_at`, `archived_by`, `archive_reason`; бизнес-статус не меняется; история сохраняется |
| Контакты, учётные записи клиента | деактивация (`status`), не удаление; логин можно заблокировать |
| Вложения | удаляются вместе с архивом родительской сущности после grace-периода (по умолчанию 30 дней), если отсутствуют причины к хранению |
| Уведомления | purge через 90 дней (параметр) |
| `integration_logs` | хранение 90 дней (параметр), архивная выгрузка |
| `integration_outbox` / `integration_inbox` | обработанные payload/записи удаляются через 30 дней; ключи дедупликации — отдельно |
| `integration_inbox_keys` | `(source, external_id)` + `payload_hash` хранятся 365 дней (параметр), не удаляются вместе с payload |
| `audit_logs` | не редактируется и не удаляется через приложение; полный срок хранения определяется организационной политикой (архивная выгрузка; по умолчанию без авто-purge) |
| Резервы, снимки остатков, списанные детали | сохраняются вместе с заказом; снимки остатков можно агрегировать по заданному горизонту |

Архивирование — независимый признак хранения. `archived_at`/`archived_by`/`archive_reason` не входят в state machine и не меняют partial unique; архивный заказ с активным бизнес-статусом продолжает учитываться как активный.

Значения 30/90/365 дней — стартовые параметры, выносятся в конфигурацию и могут настраивать Administrator.

## 9. Смежные артефакты

- [ADR-0001](adr/0001-architecture-and-boundaries.md) — границы модулей, клиентская идентичность, филиалы, Identity, резервирование, правила архивирования.
- [Черновики Milestone 0](milestone-0-issues.md) — задачи Milestone 0 (проверка этой схемы, API-контракт, контракт 1С, статус-машина и матрица прав).