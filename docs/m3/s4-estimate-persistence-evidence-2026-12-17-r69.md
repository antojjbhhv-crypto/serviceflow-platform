# ServiceFlow r69 — S4.1 versioned Estimate/EstimateItem (G1/G9 partial, migration 18)

- **Ревизия:** r69 (review candidate), 2026-12-17
- **База:** r68 (рабочая копия `r67-work`, сохранённая в `A:\serviceflow-platform-v0.1-r68-2026-12-17.zip`)
- **Основание:** продолжение S4 по указанию владельца; приоритет после G2/S7 — версионные сметы G1/G9.
- **Статус:** кандидат на ревью; **не v1.0.0**; S4 формально не закрыт; G9 (D-09) остаётся открытым.

## 1. Что добавлено

### 1.1. Доменная модель (M2 §10.13/§10.14, ER §4.1–4.2/§6.4)

- `Estimate` (`src/ServiceFlow.Domain/Operations/Estimate.cs`): `WorkOrderId`, `Version >= 1`, `Status` (`Draft`, `PendingApproval`, `Approved`, `Rejected`), итоги `LaborTotal`/`PartsTotal`/`ExtraTotal`/`Total`, `Currency` (3 буквы, default `RUB`), `ApprovedBy`, `ApprovedAt`, `RejectionReason`, `ValidUntil`, `CreatedAt`, позиции `Items`.
- `EstimateItem`: `Kind` (`Labor`, `Part`, `Extra`), `Description`, `PartId` (обязателен только для `Part`), `Quantity > 0`, `UnitPrice >= 0`, `LineTotal = round(quantity * unitPrice, 2)` half-up.
- Правила: `AddItem`/`RemoveItem` только в `Draft` (иначе 409); `Submit` требует хотя бы одну позицию; `Approve`/`Reject` только из `PendingApproval`, `Reject` требует причину (1–1000 символов после trim); `Approved` неизменяема (EST-06, EST-11), `Rejected` терминальна (EST-05); `Decline` допустим из `Draft`/`PendingApproval`; итоги — сумма округлённых `line_total` (EST-08).
- `WorkOrder`: `CompleteDiagnosis(diagnosis)` без выдуманных legacy-стоимостей, `ApplyApprovedEstimate(labor, parts, extra)` (extra складывается в `PartsCost`), `MarkEstimateDecisionApproved/Rejected`; `ServiceRequest.CloseForRepairDeclined(reason)`.

### 1.2. Persistence (миграция 18)

- Миграция `20261217151911_S41EstimatePersistence` (Designer + snapshot): таблицы `estimates` и `estimate_items`.
- Ограничения: `ck_estimates_status`, `ck_estimates_version_positive`, `ck_estimates_currency_format` (`^[A-Z]{3}$`), `ck_estimates_totals_non_negative` (`total = labor_total + parts_total + extra_total`, non-negative), `ck_estimates_approval_metadata` (approved_by/approved_at только для `Approved`), `ck_estimates_rejection_metadata` (непустая причина только для `Rejected`); `ck_estimate_items_kind/quantity_positive/unit_price_non_negative/part_reference`.
- Индексы: `ux_estimates_work_order_version` (UNIQUE `(work_order_id, version)`), `ux_estimates_approved_per_work_order` (partial unique `work_order_id WHERE status = 'Approved'`), `ix_estimate_items_estimate_id`, `ix_estimate_items_part_id`, `IX_estimates_approved_by`.
- FK `RESTRICT`: `estimates.work_order_id → work_orders`, `estimates.approved_by → users`, `estimate_items.estimate_id → estimates`, `estimate_items.part_id → parts`.
- `Items` — доменный список (EF `Ignore`); позиции читаются и пишутся явно через `EstimateItems` в репозитории (`GetEstimatesAsync`, `GetEstimateAsync`, `LockEstimateAsync`, `AddEstimateItemAsync`, `RemoveEstimateItemAsync`). `Id` обеих сущностей — `ValueGeneratedNever` (клиентский Guid).
- `Down` удаляет `estimate_items` и `estimates`.

### 1.3. Application и API

- `OperationsService`: `GetEstimatesAsync`, `GetLatestEstimateAsync`, `GetEstimateAsync`, `CreateEstimateDraftAsync`, `AddEstimateItemAsync`, `RemoveEstimateItemAsync`, `SubmitEstimateAsync`, `ApproveEstimateVersionAsync`, `RejectEstimateVersionAsync`, `DeclineRepairAsync`.
- Создание черновика: только заказ в `Diagnosis`/`AwaitingApproval`, без утверждённой сметы; версия `max + 1` (EST-02/EST-05/EST-11).
- Согласование: заказ `AwaitingApproval`, одна утверждённая смета (EST-03), `ApprovedBy`/`ApprovedAt` = текущий пользователь и UTC-время; итоги копируются в `work_orders.labor_cost/parts_cost`, `estimate_decision = Approved`, заказ `Approved`, заявка `Accepted`.
- Отклонение версии: заказ остаётся `AwaitingApproval`, заявка — `WaitingCustomer`. Окончательный отказ: заказ `Rejected`, заявка `Closed`, `closed_reason` = причина.
- Доступ: чтение — staff и Customer только для заказов своего `customer_user_accounts`; запись — Administrator/Dispatcher/Technician (Technician только по назначенному заказу, G15-X11); решения — Administrator/Customer (Customer только своего клиента). Проверка выполняется в сервисе до/после блокировок транзакции.
- Аудит и Outbox: `estimate.draft.created`, `estimate.item.added`, `estimate.item.removed`, `estimate.submitted`, `estimate.approved`, `estimate.rejected`, `estimate.repair_declined`; события `EstimateDraftCreated`, `EstimateItemAdded`, `EstimateItemRemoved`, `EstimateSubmitted`, `EstimateApproved`, `EstimateVersionRejected`, `RepairDeclined` (+ `WorkOrderStatusChanged` при смене статуса заказа).
- Маршруты `/api/v1`: `GET/POST /work-orders/{id}/estimates`, `GET /work-orders/{id}/estimates/latest`, `GET /estimates/{id}`, `POST /estimates/{id}/items`, `DELETE /estimates/{id}/items/{itemId}`, `POST /estimates/{id}/submit|approve|reject|decline`.
- Прежние маршруты `POST /work-orders/{id}/estimate/approve|reject` и `CompleteDiagnosis(diagnosis, laborCost, partsCost)` сохранены; новый версионный путь их не затрагивает.

### 1.4. Тесты

- Unit `tests/ServiceFlow.UnitTests/Operations/EstimateDomainTests.cs` (9 фактов): half-up по строкам и итоги, валидация позиций/вида/PartId, удаление и пересчёт, submit/pending-неизменяемость, `Approved`-неизменяемость, `Rejected`-терминальность, `Decline`, валюта, helpers `WorkOrder`.
- Integration `tests/ServiceFlow.IntegrationTests/Operations/EstimateVersionedIntegrationTests.cs` (2 факта): полный версионный сценарий через HTTP (draft v1 → позиции → submit → отклонение версии клиентом → v2 → approve → итоги/статусы → неизменяемость → конфликты доступа → чужой клиент 403 → прямой SQL 23505 на дубликаты частичного/полного уникальных индексов → decline → заказ `Rejected`, заявка `Closed` → аудит/outbox → чужой техник 403); ролевые запреты (Customer/WarehouseManager на создание, Dispatcher на approve, Customer без member на чтение/approve, 404 на несуществующую смету).
- `PostgreSqlMigrationTests`: 18 миграций, `estimates`/`estimate_items` существуют; миграция и `Down` проверены на одноразовой БД.

### 1.5. Документация

- `docs/api.md`: раздел «Versioned estimates (S4.1, G1/G9 partial)».
- `docs/database.md`: таблицы `estimates`/`estimate_items` и описание миграции `20261217151911_S41EstimatePersistence`.
- `README.md` / `README.ru.md`: отмечен S4.1 baseline и открытый G9; прежние открытые пункты не закрывались.

## 2. Проверки r69

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (модель = 18 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **49/49 passed** (r68: 40; +9) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **262/262 passed** (r68: 260; +2) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 179 skipped, 0 failed |
| Миграции на чистой БД (`sf_dbg`): 18 применены, затем `migrate 0` | Успешно; `sf_dbg` удалена |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Python `compileall` / metrics / mock | Не перепроверялись (Python-код не менялся) |
| Frontend build/Vitest | Не перепроверялись (frontend не менялся; `node_modules` в этой копии отсутствуют) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись (SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся; G7b не принят; CAT-03 вне v1; открытые gates не менялись.
- Миграций 18 (новая `S41EstimatePersistence`); `Down` удаляет только `estimate_items`/`estimates`.
- Git, CI, Production и внешние системы не затрагивались.

## 4. Остаётся

- G9 (D-09): налоги, `valid_until`, перечень валют, пересогласование — нужно решение владельца; до него legacy `estimate/approve|reject` и версионный путь сосуществуют.
- S4: финальный протокол диагностики (`Diagnostic`/`is_final`), матрица конкурентных тестов 40001/40P01, демо-сценарий S4.7.
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a); S7: durable outbox/1C-компенсация отмены.
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
