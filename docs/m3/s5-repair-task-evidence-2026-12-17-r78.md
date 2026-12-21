# ServiceFlow r78 — S5.3 RepairTask (G15 rev 11 + решение владельца 2026-12-17)

- **Ревизия:** r78 (review candidate), 2026-12-17
- **База:** r77 (`A:\serviceflow-platform-v0.1-r77-2026-12-17.zip`)
- **Основание:** план владельца «Общий план завершения ServiceFlow до v1.0.0» (блок A, S5.3 RepairTask) и ответы владельца от 2026-12-17: «Открыть S5.3 сейчас» (G8 остаётся для S5.4) и «RepairTask-Key» (идемпотентность `AddRepairTask`).
- **Статус:** кандидат на ревью; **не v1.0.0**; техническая готовность — да, формальное принятие — отдельно. Остальные gates не закрываются.

## 1. Решение владельца и ER-addendum

- `docs/m3/decisions/g15-repairtask-s53-er-addendum-rev1.md`: (а) S5.3 открыт без G8 (буферы, travel time, межфилиальные правила, пересечения WorkLog не входят в S5.3); (б) идемпотентность `AddRepairTask` — заголовок `RepairTask-Key` (16..128 видимых ASCII, кроме запятой), колонки `client_key`/`request_fingerprint`, UNIQUE `(work_order_id, client_key) WHERE client_key IS NOT NULL`; G5 `Idempotency-Key` на эту команду не расширяется.
- ER rev 5.2.3 §4.4.2 (`docs/er-diagram.md`): `REPAIR_TASKS` + `client_key`/`request_fingerprint`, CHECK-и, partial UNIQUE, FK `RESTRICT`.

## 2. Что реализовано

### 2.1. Домен и схема

- `RepairTask` (`src/ServiceFlow.Domain/Operations/RepairTask.cs`): статусы `PLANNED`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED` (верхний регистр API/БД); `Create` (PLANNED, `description` 1..1000 после trim, `planned_hours` >= 0, 2 знака), `Update` (только в PLANNED), `Start` (PLANNED → IN_PROGRESS), `Complete` (IN_PROGRESS → COMPLETED), `Cancel(reason)` (PLANNED/IN_PROGRESS → CANCELLED, причина 1..1000; системные коды `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED`); `COMPLETED`/`CANCELLED` терминальны; прямой `PLANNED → COMPLETED` запрещён; повтор/недопустимый переход → `InvalidOperationException` с `INVALID_STATE`/`TERMINAL_STATE`, `current_status`, `expected_target_status`, `allowed_commands` в сообщении (G15 §6).
- Миграция `20261217164000_S53RepairTaskPersistence` (23-я): таблица `repair_tasks`, CHECK `ck_repair_tasks_status`, `ck_repair_tasks_planned_hours`, `ck_repair_tasks_actual_hours`, `ck_repair_tasks_description_not_empty`, `ck_repair_tasks_client_key`; индексы `ix_repair_tasks_work_order_id`, `ux_repair_tasks_work_order_client_key`; FK `FK_repair_tasks_work_orders_work_order_id` `RESTRICT`. `actual_hours` nullable и в S5.3 командами не заполняется (вопрос G15 §9 п. 4 — учёт времени через WorkLog/G16).

### 2.2. Команды, роли, синхронизация с WorkOrder

- `AddRepairTaskAsync` / `AddRepairTaskWithReplayAsync`: назначаемый Technician, Dispatcher, Administrator; заказ не в `QualityCheck`/`Completed`/`Delivered`/`Cancelled`/`Rejected`; ключ `RepairTask-Key` — повтор с тем же содержимым возвращает 200 и существующую задачу без второй записи аудита/outbox, другое содержимое — 409 `REPAIR_TASK_KEY_CONFLICT`; тот же ключ в другом заказе — отдельная область; без заголовка — обычный create. Первичная проверка ключа идёт после блокировки корня `WorkOrder` `FOR UPDATE` (M2 §12.4), поэтому конкурентные одинаковые ключи сериализуются.
- `UpdateRepairTaskAsync`: только `PLANNED` и только у незакрытого/не quality-заказа; статус не меняется.
- `StartRepairTaskAsync` / `CompleteRepairTaskAsync`: **только назначенный Technician** (Dispatcher/Administrator получают 403, включая role-политику эндпоинта); заказ только `InProgress`; в `Rework` — 409 «StartRework first».
- `CancelRepairTaskAsync`: Dispatcher, Manager, Administrator; причина 1..1000; заказ не в `QualityCheck`/`Completed`/`Delivered`/`Cancelled`/`Rejected`.
- Аудит: `repairtask.added`, `repairtask.updated`, `repairtask.started`, `repairtask.completed`, `repairtask.cancelled`; JSON `details` содержит `repair_task_id`, `work_order_id`, `previous_status`, `new_status`, `reason`, `system_code`, `actor_user_id`, `request_id`; событие outbox: `RepairTaskAdded`, `RepairTaskUpdated`, `RepairTaskStarted`, `RepairTaskCompleted`, `RepairTaskCancelled`.
- Синхронизация с заказом (G15-X6/X7): `CompleteWorkOrder` (→ `QualityCheck`), `PassQualityAsync` (→ `Completed`), `DeliverAsync` (→ `Delivered`) отклоняются с 409 при наличии `PLANNED`/`IN_PROGRESS` задач. `CancelWorkOrderCoreAsync` (человеческая и системная отмена), `DeclineRepairAsync` и legacy `RejectEstimateAsync` отменяют открытые задачи в той же транзакции системной командой с кодом `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED`; аудит записывается от `SystemActor.UserId` (`00000000-0000-0000-0000-000000000001`) с `system_code`; завершённые задачи сохраняются.

### 2.3. API

- `GET /api/v1/work-orders/{id}/repair-tasks`, `GET /api/v1/repair-tasks/{id}` (staff);
- `POST /api/v1/work-orders/{id}/repair-tasks` (Administrator/Dispatcher/Technician; заголовок `RepairTask-Key` необязателен; повтор ключа → 200, создание → 201);
- `PUT /api/v1/repair-tasks/{id}` (Administrator/Dispatcher/Technician);
- `POST /api/v1/repair-tasks/{id}/start|complete` (только роль Technician + проверка назначения);
- `POST /api/v1/repair-tasks/{id}/cancel` (Administrator/Dispatcher/Manager).
- DTO `RepairTaskDto`: `id`, `workOrderId`, `description`, `plannedHours`, `actualHours`, `status`, `createdAt`, `clientKey`.

### 2.4. Документация

- `docs/er-diagram.md` rev 5.2.3 (§4.4.2), `docs/m3/decisions/g15-repairtask-s53-er-addendum-rev1.md`, `docs/api.md` (раздел Repair tasks), `docs/database.md`, `README.md`/`README.ru.md`, `docs/m3/implementation-roadmap.md` (фактическое состояние на r78), `docs/m3/gates-status-2026-12-17-r77.md` (§5 — обновление r78).

## 3. Тесты и проверки r78

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (23 миграции) |
| Unit (`ServiceFlow.UnitTests`) | **74/74 passed** (r76: 68; +6: `RepairTaskDomainTests`) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **284/284 passed** (r76: 275; +9) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 201 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |
| Python / frontend | не перепроверялись (код не менялся) |

Новые интеграционные тесты:
- `RepairTaskIntegrationTests` (5): жизненный цикл и охранные проверки (роли, статусы, `QUALITY_CHECK`/`REWORK`/`COMPLETED`, запрет прямого `PLANNED → COMPLETED`, аудит/outbox, DB CHECK/23503); RepairTask-Key (повтор 200 без дубля и второго аудита, конфликт 409, другая область заказа, невалидный/дублированный заголовок, повторный create без ключа, replay после смены статуса, конкурентные одинаковые ключи → {200, 201}, DB 23505/23514); отмена заказа с открытой/завершённой задачей (системный аудит `WORK_ORDER_CANCELLED` от системного актора); `PassQualityCheck`/`Deliver` при открытой задаче (409); конкурентные HTTP `AddRepairTask` × `Cancel` и `CancelRepairTask` × `CancelRepairTask` (ровно один успех, нет открытой задачи у закрытого заказа).
- `RepairTaskConcurrencyIntegrationTests` (4): детерминированные пары через `pg_blocking_pids` + `FOR UPDATE` корня заказа — `Add` ↔ `Complete` (обе последовательности), `Add` ↔ `Cancel`, `Cancel` ↔ `Add` с IN_PROGRESS-задачей (обе задачи отменяются системным кодом).
- `PostgreSqlMigrationTests`: 23-я миграция в списке, `repair_tasks`/индексы/CHECK/FK проверяются после применения и отката.

## 4. Инварианты

- Шесть принятых G5-документов не изменялись; G5 `Idempotency-Key` на `AddRepairTask` не расширялся.
- G15 rev 11 и `docs/m3/s0-decision-register*.md` не переписывались; открытые gates (G4, G6a, G6b, G7b, G8, G9, G10, G11, G12b, G13) не закрыты.
- `RepairTask.assigned_user_id` не вводился; авторизация по `WorkOrder.technician_id` (G15-X11).
- Миграции на непустую БД не применялись; Git/CI/Production не затрагивались.

## 5. Остаётся

- S5.4 (G8/D-07/D-08): буферы, travel time, межфилиальные правила, пересечения WorkLog, `ScheduleAfterParts`.
- G9 (сметы: валюта, налоги, `valid_until`, пересогласование) — следующий блок плана владельца.
- S6/S7 (G4/G6a), S8 (G7b/G10/G11/G13), S9, S10 (G6b/G12b), P0–P4, Release v1.0.0.
- Формальное принятие r78 владельцем — отдельно от технической готовности.
