# ServiceFlow r76 — S5.2 WorkLog (G16) with narrow ER addendum (migration 22)

- **Ревизия:** r76 (review candidate), 2026-12-17
- **База:** r75 (`A:\serviceflow-platform-v0.1-r75-2026-12-17.zip`)
- **Основание:** указание владельца от 2026-12-17: трактовка G16 подтверждена, S5.2 WorkLog — следующий этап; узкий ER baseline addendum включён в ту же ревизию. M2 §10.12, §11.6; ER §4.4.1 (G16 amendment).
- **Статус:** кандидат на ревью; **не v1.0.0**; S5 формально не закрыт; G8/D-08, G9, G15/S5.3 и S5.4 не затронуты.

## 1. Узкий ER baseline addendum по G16

- `docs/er-diagram.md`: статус «Accepted, rev 5.2.2 … G16 WorkLog amendment»; блок `WORK_LOGS` — `started_at NOT NULL`, `ended_at NULL`, `minutes NULL`; строка CHECK в §4.4 обновлена; добавлен §4.4.1 «G16 WorkLog amendment (ER addendum, rev 5.2.2)» с таблицей состояний, CHECK-ами, FK и доменными правилами.
- `docs/m3/decisions/g16-worklog-er-addendum-rev1.md`: отдельная запись addendum (область — только `WORK_LOGS`, ссылка на миграцию `20261217163513_S52WorkLogPersistence`, перечень правил и того, что не меняется).
- Другие таблицы, §4.2, ADR, M2, S0 Decision Register, G8/G15/G9 не изменялись.

## 2. Что добавлено

### 2.1. Доменная сущность `WorkLog` (M2 §10.12)

- `WorkLog` (`src/ServiceFlow.Domain/Operations/WorkLog.cs`): `WorkOrderId`, `TechnicianId`, `StartedAt` (NOT NULL), `EndedAt` (nullable), `Minutes` (nullable int), `Comment` (<= 1000). `Start(...)` создаёт открытую запись (`EndedAt = null`, `Minutes = null`). `Stop(endedAt)` допускает `endedAt >= StartedAt` и вычисляет `Minutes = floor((endedAt - StartedAt) / 60s)`; повторная остановка → `InvalidOperationException` (409); ручного ввода `minutes` нет ни в домене, ни в API.

### 2.2. Persistence (миграция 22)

- Миграция `20261217163513_S52WorkLogPersistence` (Designer + snapshot): таблица `work_logs` (`work_order_id → work_orders(id)`, `technician_id → users(id)` — FK `RESTRICT`, `started_at NOT NULL`, `ended_at NULL`, `minutes NULL`, `comment text`).
- CHECK `ck_work_logs_state`: `(ended_at IS NULL AND minutes IS NULL) OR (ended_at >= started_at AND minutes = floor(extract(epoch FROM (ended_at - started_at)) / 60))`; `ck_work_logs_minutes_non_negative`: `minutes IS NULL OR minutes >= 0`; индексы `ix_work_logs_work_order_id`, `ix_work_logs_technician_id`; `Id` — `ValueGeneratedNever`; `Down` удаляет таблицу.

### 2.3. Application и API

- `OperationsService`: `GetWorkLogsAsync(workOrderId?)`, `GetWorkLogAsync(id)`, `StartWorkLogAsync(workOrderId, request?)`, `StopWorkLogAsync(workOrderId)`.
- `StartWorkLogAsync`: блокировка корня `WorkOrder` `FOR UPDATE` (M2 §12.4); доступ через `EnsureTechnicianMayActOn` (назначенный техник/Administrator/Dispatcher); заказ только `InProgress`/`Rework`; техник назначен; при уже открытой записи этого техника по заказу → 409; `startedAt = UTC now`; аудит `worklog.started`, событие `WorkLogStarted`.
- `StopWorkLogAsync`: блокировка корня `WorkOrder`; далее блокировка открытой записи этого техника по заказу `FOR UPDATE`; закрытие с `endedAt = UTC now` и расчётом `minutes`; нет открытой записи → 404; аудит `worklog.stopped`, событие `WorkLogStopped`.
- Маршруты: `GET /api/v1/work-orders/{id}/work-logs`, `GET /api/v1/work-logs/{id}` (staff); `POST /api/v1/work-orders/{id}/work-logs/start`, `POST /api/v1/work-orders/{id}/work-logs/stop` (Administrator/Dispatcher/Technician).
- Рубильник «один открытый WorkLog на техника и заказ» — прикладная проверка под блокировкой корня (отдельный partial unique индекс не вводился: ER его не требует).
- Пересечения интервалов не проверяются (G8/D-08). Никаких операций переноса записи между заказами нет.

### 2.4. Тесты

- Unit `tests/ServiceFlow.UnitTests/Operations/WorkLogDomainTests.cs` (8 фактов/кейсов): валидация `Start`, открытая запись имеет `null` `EndedAt`/`Minutes`, floor-расчёт для `0:00:00`…`2:05:00`, валидация `endedAt < startedAt`/`default`, запрет повторной остановки, `endedAt == startedAt` → 0 минут.
- Integration `tests/ServiceFlow.IntegrationTests/Operations/WorkLogIntegrationTests.cs` (2 факта): запрет старта в `Draft` и `Scheduled` (409); чужой техник и WarehouseManager → 403; успешный старт → 201 (`endedAt`/`minutes` null); повторный старт → 409; чужой стоп → 403; остановка → `minutes` = floor и совпадает с SQL-расчётом; стоп без открытой записи → 404; прямой SQL с процентами, не совпадающими с интервалом → `23514`, и `ended_at < started_at` → `23514`; список/детали; старт/стоп в `Rework` после `quality/fail`; аудит и outbox; конкурентный старт двумя сессиями → `[201, 409]`, в БД одна открытая запись.
- `PostgreSqlMigrationTests`: 22 миграции, `work_logs` существует.

### 2.5. Документация

- `docs/er-diagram.md` (addendum §4.4.1), `docs/m3/decisions/g16-worklog-er-addendum-rev1.md`, `docs/api.md` (раздел «Work time records (S5.2, G16)»), `docs/database.md` (таблица и миграция), `README.md`/`README.ru.md`, `docs/m3/implementation-roadmap-rev0.4.md` (отметки S5.1/S5.2).

## 3. Проверки r76

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (22 миграции) |
| Unit (`ServiceFlow.UnitTests`) | **68/68 passed** (r75: 60; +8) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1) | **275/275 passed** (r75: 273; +2) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 192 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |

## 4. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись (G8/D-08 не проверяются, G9 и G15 не тронуты).
- Миграций 22; `Down` удаляет только `work_logs`; ER-документ и миграция отражают одно и то же правило.
- Git/CI/Production не затрагивались.

## 5. Остаётся

- G15 → S5.3 RepairTask (решение владельца ожидается); G8 → S5.4 (D-07/D-08); `ScheduleAfterParts` (System).
- S6 контракт 1С (G4/G6a); S7 durable outbox/1C-компенсация; G9 (D-09).
- S8: G7b, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
