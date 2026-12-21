# ServiceFlow r68 — r67 verification, S71 migration upgrade tests and SYSTEM cancellation actor

- **Ревизия:** r68 (review candidate), 2026-12-17
- **База:** r67 (`A:\serviceflow-platform-v0.1-r67-2026-12-17-from-r66.zip`)
- **Основание:** продолжение S7/G2 по указанию владельца; r67 подготовлен внешним ревью, в этой среде выполнен его фактический прогон и закрыт SYSTEM-актор.
- **Статус:** кандидат на ревью; **не v1.0.0**; формально G2/S7 не закрыт.

## 1. Проверка r67 в среде .NET 10 + PostgreSQL 18.1

- Архив r67: SHA-256 `43414f4f7803ccccfd44996ba6052be5829555ac5bdae92cd174c5d4da2a0ce7` (1 963 433 Б) — совпадает; manifest `dc829f38…e48e`, 410/411, 0 расхождений; 6/6 G5-документов неизменны.
- `dotnet build ServiceFlow.sln -c Release` — 0/0; unit **40/40**; integration на PostgreSQL 18.1 — **256/256**; без подключения — 83 passed / 173 skipped / 0 failed.
- Все staff-ветки отмены r67 (SERVICE_CENTER/CUSTOMER, Manager после начала и для COMPLETED, FAILED→CANCELLED, метаданные отмены) фактически проходят.

## 2. Что добавлено в r68

### 2.1. SYSTEM-актор и команда `CancelWorkOrderBySystemAsync` (закрывает первый остаток r67)

- `ServiceFlow.Domain.Operations.SystemActor`: `UserId = 00000000-0000-0000-0000-000000000001`, `user_name = 'system'`.
- Миграция 17 `20261217180000_S72SystemActor`: вставляет `system` в `users` (`branch_id NULL`, `password_hash NULL`, без ролей, `status = 'ACTIVE'`); `Down` удаляет строку только если на неё не ссылаются `work_orders.cancelled_by`.
- `OperationsService.CancelWorkOrderBySystemAsync(id, SystemCancelWorkOrderRequest(reason, reasonCode = "OTHER"), ct)`:
  - доступно только актору с `UserId == SystemActor.UserId`, `IsAuthenticated`, пустыми ролями; иначе `ForbiddenOperationException`;
  - `CUSTOMER_DECLINED` запрещён для SYSTEM (400);
  - `CancelWorkOrderCoreAsync` (общий с человеческой отменой): блокировки `ServiceRequest → WorkOrder → PartReservation`; `SYSTEM` только до начала ремонта (`started_at IS NULL`, статус не `Completed`), иначе 409;
  - заявка возвращается в `TRIAGED`; аудит/outbox содержат `initiator=SYSTEM`, `cancelledBy=<system id>`, `reasonCode`; резервы и компенсация как в r67.
- Публичный `CancelWorkOrderAsync` по-прежнему отклоняет `initiator=SYSTEM` (`ForbiddenOperationException`); HTTP-маршрута для системной отмены нет.

### 2.2. Тесты

- `SystemCancellationIntegrationTests` (2 теста): системная отмена до начала (метаданные, `cancelled_by = system`, SR `Triaged`, аудит/outbox, `system` без пароля/ролей/филиала); ограничения — человеческий актор получает 403, публичный метод с `SYSTEM` → 403, `CUSTOMER_DECLINED` → 400, после начала ремонта → 409 без изменения заказа/заявки.
- `WorkOrderCancellationMigrationUpgradeTests` (2 теста): S71 на историческом `Cancelled`-заказе падает (RAISE, `23514`-класс `RaiseException`), миграция не применена, колонка `cancellation_reason` на месте, новые колонки отсутствуют, строка не изменена; S71 на чистой r66-БД применяется (5 колонок, `cancellation_reason` удалена, метаданные `Draft` NULL), затем Down откатывает (старые колонки удалены, `cancellation_reason NOT NULL` пустая).
- `PostgreSqlMigrationTests`: 17 миграций; проверка `system`-актора (NULL password/branch, нет ролей).
- `PersistedIdentitySeedTests`: ожидание 2 пользователей (seed admin + system актор).

### 2.3. Документация

- README.md / README.ru.md, docs/api.md, docs/database.md: описаны S72-миграция и системная отмена; прежний остаток «trusted SYSTEM cancellation identity» снят, «durable cancellation/1C reconciliation (G4/G6a)» остаётся.

## 3. Проверки r68

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit (`ServiceFlow.UnitTests`) | **40/40 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **260/260 passed** (r67: 256; +4 теста) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 177 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Frontend build / Vitest | без изменений фронтенда в r67–r68; ранее 240.58 kB / 3/3 |

## 4. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1; остальные отложенные gates не менялись.
- Миграций 17 (S71 r67 + новая S72); таблицы `work_orders`/`users` расширены только по плану S7.
- Git, CI, Production и внешние системы не затрагивались.

## 5. Остаётся

- G2/S7: durable outbox/inbox и компенсация через 1С (G4/G6a), `SYSTEM`-отмена после начала (только Manager-подтверждённая staff-ветка).
- S4: версионные `Estimate`/`EstimateItem` (G1/G9), диагностика-протокол.
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a).
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
