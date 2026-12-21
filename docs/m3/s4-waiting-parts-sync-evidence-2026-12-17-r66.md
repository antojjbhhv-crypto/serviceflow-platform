# ServiceFlow r66 — WAITING_PARTS synchronization on part reservation

- **Ревизия:** r66 (review candidate), 2026-12-17
- **База:** r65 (`A:\serviceflow-platform-v0.1-r65-2026-12-17.zip`)
- **Основание:** продолжение S4/S6 по указанию владельца; M2 §11.4/§12.3, ER §6.2/§6.3.
- **Статус:** кандидат на ревью; **не v1.0.0**; остальные отложенные gates не менялись.

## 1. Что добавлено в r66

- Домен: `WorkOrder.WaitForParts()` теперь допускает переход `IN_PROGRESS → WAITING_PARTS` (доп. детали в ходе ремонта) в дополнение к `APPROVED|SCHEDULED → WAITING_PARTS`.
- `ReservePartAsync` (финализация после ответа 1С):
  - блокировки в порядке M2 §12.4: `ServiceRequest → WorkOrder → PartReservation` (добавлен `GetWorkOrderServiceRequestIdAsync`);
  - после успешного `MarkReserved` и начисления `parts_cost`: если заказ в `APPROVED|SCHEDULED|IN_PROGRESS` → `order.WaitForParts()`;
  - если ремонт уже начат (`started_at IS NOT NULL`) и заявка в `IN_PROGRESS` → `request.WaitForParts()`;
  - `EnsureStatusPairAllowed` до commit; аудит `request.status_synced` + outbox `ServiceRequestStatusChanged` (при смене SR) и `WorkOrderStatusChanged`.
- Новый тест в `PartsReservationSagaIntegrationTests`: `Reservation_success_moves_started_order_and_request_to_waiting_parts_and_keeps_pair_valid`:
  - `Approved` + `Accepted` → после резерва `WO WaitingParts`, SR остаётся `Accepted` (пара допустима при `started_at IS NULL`);
  - `InProgress` + `started_at` + SR `InProgress` → после резерва `WO WaitingParts` и `SR WaitingParts`.

## 2. Проверки r66

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit (`ServiceFlow.UnitTests`) | **38/38 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **254/254 passed** (r65: 253; +1 тест) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 171 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Frontend build / Vitest | без изменений фронтенда; ранее 240.58 kB / 3/3 |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1; остальные отложенные gates не менялись.
- Схема БД не менялась (15 миграций, как в r64).
- Git, CI, Production и внешние системы не затрагивались.

## 4. Остаётся

- G2/S7: `cancel_initiator`/`cancel_reason_code`, Manager-подтверждение отмены после начала, customer-отмена → SR `CLOSED`.
- S4: версионные `Estimate`/`EstimateItem` (G1/G9), диагностика как отдельный протокол.
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a).
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
