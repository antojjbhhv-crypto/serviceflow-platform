# ServiceFlow r65 — ServiceRequest ↔ WorkOrder status synchronization (M2 §11.4/§12.3, ER §6.1/§6.3)

- **Ревизия:** r65 (review candidate), 2026-12-17
- **База:** r64 (`A:\serviceflow-platform-v0.1-r64-2026-12-17.zip`)
- **Основание:** продолжение S3/S4 по указанию владельца; G14 принят в r63; остальные отложенные gates не менялись.
- **Статус:** кандидат на ревью; **не v1.0.0**.

## 1. Что добавлено в r65

### 1.1. Доменные команды синхронизации `ServiceRequest` (M2 §11.4)

- `MarkWaitingForCustomer()` — `ACCEPTED|IN_PROGRESS → WAITING_CUSTOMER` (заказ перешёл в `AWAITING_APPROVAL`).
- `MarkEstimateApproved(workStarted)` — `WAITING_CUSTOMER → ACCEPTED` (ремонт не начат) или `IN_PROGRESS` (уже идёт).
- `MarkWaitingForParts()` / `MarkPartsReceived()` — `IN_PROGRESS ↔ WAITING_PARTS` (резервные команды; сейчас не вызываются процессом).
- `MarkWorkStarted()` — `ACCEPTED → IN_PROGRESS` (старт заказа).
- `ReturnToTriage()` — `ACCEPTED|IN_PROGRESS|WAITING_CUSTOMER|WAITING_PARTS → TRIAGED` (отмена заказа сервисным центром).
- `CloseWithoutResolution(reason?)` — `WAITING_CUSTOMER → CLOSED` с `closed_at`/`closed_reason` (окончательный отказ по смете).

### 1.2. Синхронизация в командах `WorkOrder` (M2 §12.3/§12.4)

- `TransitionWorkOrderCoreAsync`: блокировка `WorkOrder` (`FOR UPDATE`) → `ServiceRequest` (`FOR UPDATE`) → переход → синхронющее действие → `EnsureStatusPairAllowed` **до commit** → аудит `workorder.*` + `request.status_synced` + outbox `WorkOrderStatusChanged` / `ServiceRequestStatusChanged`.
- Карта переходов:
  - `CompleteDiagnosis` (`DIAGNOSIS → AWAITING_APPROVAL`) → SR `WAITING_CUSTOMER`.
  - `ApproveEstimate` (`AWAITING_APPROVAL → APPROVED`) → SR `ACCEPTED`/`IN_PROGRESS` в зависимости от `StartedAt`.
  - `RejectEstimate` (`AWAITING_APPROVAL → REJECTED`) → SR `CLOSED` (`closed_reason = "Repair refused by the customer."`).
  - `Start` (`SCHEDULED|REWORK → IN_PROGRESS`) → SR `IN_PROGRESS` (если SR `ACCEPTED`; при rework SR уже `IN_PROGRESS`).
  - `PassQualityCheck` (`QUALITY_CHECK → COMPLETED`) → SR `RESOLVED`.
  - `Deliver` (`COMPLETED → DELIVERED`) → SR остаётся `RESOLVED` (закрытие — отдельной командой `POST /requests/{id}/close` с причиной).
  - `CancelWorkOrderAsync` — блокировка `WorkOrder` → `ServiceRequest`; после `Cancel` (до и после начала) SR → `TRIAGED` (по ER §6.1/M2 §11.4 «сервисный центр»; разделение `cancel_initiator` customer→CLOSED и подтверждение Manager после начала остаётся открытым G2/S7 пунктом).
- `EnsureStatusPairAllowed` уточнён под ER §6.3: `DELIVERED` допускает SR `RESOLVED|CLOSED`; `CANCELLED|REJECTED` — SR `NEW|TRIAGED|REJECTED|CLOSED`; активные пары — по матрице §12.3 (`RESOLVED` ↔ `COMPLETED`).

### 1.3. Тесты

- Новый `WorkOrderLifecycleSyncIntegrationTests` (3 теста):
  1. полный жизненный цикл Draft→Diagnosis→AwaitingApproval→Approved→Scheduled→InProgress→QualityCheck→Rework→InProgress→Completed→Delivered→SR Closed с проверкой пары статусов SR/WO на каждом шаге и аудитом `request.status_synced`;
  2. отмена до начала (`Draft → Cancelled`, SR `Triaged`, новый заказ с следующим `WO-…`) и отмена после начала (`InProgress → Cancelled`, SR `Triaged`);
  3. отказ от сметы: WO `Rejected`, SR `Closed` с `closed_reason`, повторный triage → 409.

## 2. Проверки r65

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit (`ServiceFlow.UnitTests`) | **38/38 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **253/253 passed** (r64: 250; +3 sync-теста) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 170 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Frontend build / Vitest | без изменений фронтенда; ранее 240.58 kB / 3/3 |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1; остальные отложенные gates (G1, G2, G4, G6a/b, G8, G9, G10, G11, G12b, G13, G15-S5, G16) не менялись.
- Схема БД не менялась (15 миграций, как в r64).
- Git, CI, Production и внешние системы не затрагивались.

## 4. Остаётся

- S3/S4: `WAITING_PARTS`-синхронизация при резервировании запчастей (`ReservePartAsync` не переводит WO/SR в `WaitingParts`), «полное» открытие/закрытие через Customer-инициацию и Manager-подтверждение (G2), версионные Estimate/EstimateItem (G1/G9).
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a); S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
