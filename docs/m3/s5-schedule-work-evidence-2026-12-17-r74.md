# ServiceFlow r74 — S5.1(b): ScheduleWork от существующего Appointment (M2 §11.7 / ScheduleWork)

- **Ревизия:** r74 (review candidate), 2026-12-17
- **База:** r73 (`A:\serviceflow-platform-v0.1-r73-2026-12-17.zip`)
- **Основание:** продолжение S5.1 по указанию владельца: `ScheduleWork` в M2 §11.7 требует существующее назначение `PLANNED`/`CONFIRMED` для заказа и техника. G8 (D-07/D-08) остаётся открытым: буферы, перемещение, межфилиальные правила, S5.4 и S5.2/S5.3 не реализовывались.
- **Статус:** кандидат на ревью; **не v1.0.0**; S5 формально не закрыт.

## 1. Что добавлено

- `WorkOrder.ScheduleFromAppointment()` (`OperationsEntities.cs`): `Approved`/`WaitingParts` → `Scheduled` (переиспользует `Require`, пара статусов проверяется `EnsureStatusPairAllowed`).
- `OperationsService.ScheduleWorkFromAppointmentAsync(workOrderId, scheduledAt)`: блокировки `ServiceRequest → WorkOrder` (M2 12.4); заказ `Approved`/`WaitingParts`; техник назначен; существует `Appointment` этого заказа и техника в `Planned`/`Confirmed` с `StartsAt <= scheduledAt < EndsAt`; заказ → `Scheduled`, заявка остаётся `Accepted`; аудит `workorder.scheduled`, событие `WorkOrderStatusChanged`. Без appointment / вне интервала → 409.
- Маршрут `POST /api/v1/work-orders/{id}/schedule/appointment` (`ScheduleWorkFromAppointmentRequest { scheduledAt }`), роли Administrator/Dispatcher. Прежний `POST /work-orders/{id}/schedule` не изменён.
- Тест: `AppointmentSchedulingIntegrationTests.ScheduleWork_requires_an_active_appointment_for_the_assigned_technician` (без appointment → 409; вне интервала → 409; внутри интервала → `Scheduled`, заявка `Accepted`).
- Документация: `docs/api.md` (строка таблицы + абзац), `README.md`, `README.ru.md`.

## 2. Проверки r74

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (20 миграций; схема не менялась) |
| Unit (`ServiceFlow.UnitTests`) | **60/60 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1) | **272/272 passed** (r73: 271; +1) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed / 188 skipped / 0 (r74: 272 total → 189 skipped) |
| Временные БД `serviceflow_test_*` | удалены (0) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись; миграций 20; Git/CI/Production не затрагивались.
- Legacy `POST /work-orders/{id}/schedule` (создаёт/переносит scheduled_at напрямую) не изменён; новый путь добавляет строгую предпроверку назначения.
- `ScheduleAfterParts` (System, M2 §11.7) и S5.2–S5.4 не реализованы.

## 4. Остаётся

- S5.2 WorkLog (G16), S5.3 RepairTask (статусы после G15), S5.4 (G8/D-07/D-08), `ScheduleAfterParts`.
- S6 контракт 1С (G4/G6a); S7 durable outbox/1C-компенсация; G9 (D-09); S8–S10; P0–P4.
