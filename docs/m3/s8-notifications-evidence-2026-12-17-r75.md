# ServiceFlow r75 — S8.1 In-system notifications (migration 21)

- **Ревизия:** r75 (review candidate), 2026-12-17
- **База:** r74 (`A:\serviceflow-platform-v0.1-r74-2026-12-17.zip`)
- **Основание:** продолжение S8 по указанию владельца (S8.1 «Notifications: внутрисистемные события; не блокируют ремонт»); ER `notifications`, M2 §4 (Notifications — отображение событий, не источник истины). G7b/G10/G11/G13 остаются открытыми и не затрагивались.
- **Статус:** кандидат на ревью; **не v1.0.0**; S8 формально не закрыт.

## 1. Что добавлено

### 1.1. Доменная сущность `Notification` (ER `NOTIFICATIONS`)

- `Notification` (`src/ServiceFlow.Domain/Operations/Notification.cs`): `UserId`, `Type` (100), `Title` (200), `Body` (1000), `EntityType` (100), `EntityId`, `ReadAt`, `CreatedAt`; `MarkRead(readAt)` идемпотентно (повторное чтение не меняет `read_at`).
- Уведомление — отображение события, не источник истины; бизнес-логика на нём не строится.

### 1.2. Persistence (миграция 21)

- Миграция `20261217162317_S81Notifications` (Designer + snapshot): таблица `notifications` в форме ER (`user_id → users` FK `RESTRICT`, `type`, `title`, `body`, `entity_type`, `entity_id`, `read_at` nullable, `created_at`), индексы `ix_notifications_user_id_created_at`, `ix_notifications_entity`; `Id` — `ValueGeneratedNever`; `Down` удаляет таблицу.

### 1.3. Application и API

- `OperationsService`: `GetNotificationsAsync(unreadOnly?, page, pageSize)` (только текущий пользователь), `MarkNotificationReadAsync(id)` — блокировка строки `FOR UPDATE`, `403` для чужого уведомления, `404` для несуществующего, повторное чтение идемпотентно; внутренние `NotifyCustomerAsync`/`NotifyUserAsync`.
- Создание уведомлений в той же транзакции, что и команда (только адресные получатели из БД): `SubmitEstimateAsync` → `estimate.submitted` пользователям `customer_user_accounts` клиента заявки; `ApproveEstimateVersionAsync` → `estimate.approved` назначенному технику; `RejectEstimateVersionAsync` → `estimate.rejected` технику; `DeclineRepairAsync` → `repair.declined` технику.
- Маршруты: `GET /api/v1/notifications?unreadOnly=&page=&pageSize=` (любой аутентифицированный пользователь, только свои), `POST /api/v1/notifications/{id}/read` (получатель).
- Email и внешние каналы не реализованы (первая версия — внутрисистемные).

### 1.4. Тесты

- Integration `tests/ServiceFlow.IntegrationTests/Operations/NotificationIntegrationTests.cs`: `estimate.submitted` приходит пользователю клиентской учётки; другой пользователь не видит чужое и получает `403` на `/read`; получатель отмечает прочитанным, `unreadOnly=true` исключает прочитанное; `404` на неизвестный id; `estimate.rejected` и `estimate.approved` приходят технику; записи в `notifications` проверены SQL; ролевой запрет техника на создание назначений не изменился.
- `PostgreSqlMigrationTests`: 21 миграция, `notifications` существует.

### 1.5. Документация

- `docs/api.md` — раздел «In-system notifications (S8.1)»; `docs/database.md` — таблица и миграция; `README.md` / `README.ru.md` — отметка S8.1.

## 2. Проверки r75

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (21 миграция) |
| Unit (`ServiceFlow.UnitTests`) | **60/60 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1) | **273/273 passed** (r74: 272; +1) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 190 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись (G7b/полная RBAC не вводилась; доступ к уведомлениям — по владельцу-получателю).
- Миграций 21; `Down` удаляет только `notifications`; Git/CI/Production не затрагивались.
- Уведомления не блокируют команды ремонта: адресные получатели берутся из существующих привязок (`customer_user_accounts`, `work_orders.technician_id`), дополнительных внешних вызовов нет.

## 4. Остаётся

- S5.2 WorkLog (G16 ER-ревизия) — реализовано в r76; S5.3 RepairTask — G15 rev11 принят addendum от 2026-12-12, остаются входные условия G8 и отдельное решение по идемпотентности `AddRepairTask` (см. `gates-status-2026-12-17-r77.md`); S5.4 (G8); `ScheduleAfterParts`.
- S6 контракт 1С (G4/G6a); S7 durable outbox/1C-компенсация; G9 (D-09).
- S8: G7b, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.

## Corrigendum (r77, 2026-12-17)

Первоначальная формулировка §4 «S5.3 RepairTask (G15 не принят)» была неверной: G15 rev11 принят дополнением `docs/m3/s0-decision-register-addendum-g15.md` от 2026-12-12. Сам файл `g15-status-models-decision-rev11.md` содержит исторический заголовок «Решение: не принято» и по условиям дополнения не переписывается. Оставшиеся условия входа S5.3: G8 и отдельное решение по идемпотентности `AddRepairTask`; G16 закрыт в r76.
