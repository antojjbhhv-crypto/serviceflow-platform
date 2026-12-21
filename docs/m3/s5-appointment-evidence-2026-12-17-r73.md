# ServiceFlow r73 — S5.1 Appointment scheduling with exclusion constraint (migration 20)

- **Ревизия:** r73 (review candidate), 2026-12-17
- **База:** r72 (`A:\serviceflow-platform-v0.1-r72-2026-12-17.zip`)
- **Основание:** продолжение S5 по указанию владельца; baseline XA-07/XA-08 и M2 §11.7 (`CreateAppointment`, `RescheduleAppointment`, `CancelAppointment`). G8 (D-07/D-08) остаётся открытым: S5.4 и «затронутые сценарии S5» не реализуются; буферы/перемещение/межфилиальные правила не вводились.
- **Статус:** кандидат на ревью; **не v1.0.0**; S5 формально не закрыт.

## 1. Что добавлено

### 1.1. Доменный агрегат `Appointment` (Scheduling, ER §6.1/§4.4, M2 §11.7)

- `Appointment` (`src/ServiceFlow.Domain/Operations/Appointment.cs`): `WorkOrderId`, `TechnicianId`, `StartsAt`, `EndsAt`, `Status` (`Planned`, `Confirmed`, `Cancelled`), `Note` (до 1000 символов).
- `Create`: непустые id, `EndsAt > StartsAt` (XA-07); `Reschedule` — новые интервалы с той же проверкой, заметка сохраняется при `note = null`; `Cancel` → `Cancelled`. `Cancelled` терминален: повторные `Reschedule`/`Cancel` → `InvalidOperationException` (409, `TERMINAL_STATE`).
- Статус `Confirmed` присутствует в перечне (ER/M2), но отдельной команды подтверждения M2 §11.7 не определяет — не вводилась.

### 1.2. Persistence (миграция 20)

- Миграция `20261217160955_S51AppointmentPersistence` (Designer + snapshot): `CREATE EXTENSION IF NOT EXISTS btree_gist`; таблица `appointments` (`id`, `work_order_id → work_orders`, `technician_id → users` — FK `RESTRICT`, `starts_at`, `ends_at`, `status varchar(32)`, `note text`).
- CHECK: `ck_appointments_interval` (`ends_at > starts_at`), `ck_appointments_status` (`Planned`, `Confirmed`, `Cancelled`).
- Exclusion constraint: `ex_appointments_technician_active` — `EXCLUDE USING gist (technician_id WITH =, tstzrange(starts_at, ends_at, '[)') WITH &&) WHERE (status IN ('Planned','Confirmed'))` (XA-08, полуоткрытые интервалы — смежные назначения не пересекаются). `Down` удаляет таблицу (расширение остаётся).
- EF-модель не выражает exclusion constraint, поэтому SQL добавлен в миграцию и `has-pending-model-changes` остаётся «No changes».

### 1.3. Application и API

- `OperationsService`: `GetAppointmentsAsync(workOrderId?)`, `GetAppointmentAsync`, `CreateAppointmentAsync`, `RescheduleAppointmentAsync`, `CancelAppointmentAsync`.
- `CreateAppointmentAsync`: блокировка `WorkOrder` (корень); заказ не `Delivered`/`Cancelled`/`Rejected`; техник назначен и совпадает с `TechnicianId` запроса; прикладная предпроверка пересечений `HasOverlappingAppointmentsAsync` (тот же техник, не `Cancelled`, `starts_at < newEnd AND ends_at > newStart`) → 409; затем insert; аудит `appointment.created`, событие `AppointmentCreated`.
- `RescheduleAppointmentAsync`/`CancelAppointmentAsync`: сначала блокируется корень `WorkOrder`, затем строка `Appointment` (`FOR UPDATE`); та же предпроверка пересечений с исключением себя; аудит `appointment.rescheduled`/`appointment.cancelled`, события `AppointmentRescheduled`/`AppointmentCancelled`.
- `ExceptionHandlingMiddleware`: `DbUpdateException` с `PostgresException.SqlState = 23P01` (exclusion_violation от гонки) → `409` стандартного формата.
- Маршруты: `GET /api/v1/appointments?workOrderId=`, `GET /api/v1/appointments/{id}` (staff); `POST /api/v1/work-orders/{id}/appointments`, `PUT /api/v1/appointments/{id}`, `POST /api/v1/appointments/{id}/cancel` (Administrator/Dispatcher).

### 1.4. Тесты

- Unit `tests/ServiceFlow.UnitTests/Operations/AppointmentDomainTests.cs` (3 факта): валидация интервала/id/заметки, перенос с сохранением заметки, терминальность `Cancelled`.
- Integration `tests/ServiceFlow.IntegrationTests/Operations/AppointmentSchedulingIntegrationTests.cs` (2 факта): жизненный цикл через HTTP (чужой техник → 409, `endsAt = startsAt` → 400, создание → 201, пересечение → 409, смежный интервал → 201, прямой SQL → `23P01`, отмена → слот свободен, повторная отмена/перенос отменённого → 409, перенос в занятый слот → 409, перенос в свободный → 200, список/детали, аудит/outbox, `Delivered` заказ → 409); конкурентная гонка двух пересекающихся созданий в разных сессиях → `[201, 409]`, в БД одна активная запись.
- `PostgreSqlMigrationTests`: 20 миграций, `appointments` существует.

### 1.5. Документация

- `docs/api.md` — раздел «Scheduling: appointments (S5.1)»; `docs/database.md` — таблица `appointments`, миграция и exclusion constraint; `README.md` / `README.ru.md` — отметка S5.1 и открытых S5.2–S5.4.

## 2. Проверки r73

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (20 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **60/60 passed** (r72: 57; +3) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **271/271 passed** (r72: 269; +2) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 188 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись (G8/S5.4, G16/S5.2, S5.3-статусы не реализованы).
- Миграций 20; `Down` удаляет только `appointments`; `btree_gist` остаётся установленным расширением.
- Git/CI/Production не затрагивались.

## 4. Остаётся

- S5.2 WorkLog (G16), S5.3 RepairTask (статусы после G15), S5.4 (G8/D-07/D-08).
- S6: контракт 1С (G4/G6a); S7: durable outbox/1C-компенсация отмены; решение G9 (D-09).
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
