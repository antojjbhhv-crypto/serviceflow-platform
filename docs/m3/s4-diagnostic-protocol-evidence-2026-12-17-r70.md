# ServiceFlow r70 — S4.2 Diagnostic protocols (migration 19), completion gate

- **Ревизия:** r70 (review candidate), 2026-12-17
- **База:** r69 (`A:\serviceflow-platform-v0.1-r69-2026-12-17.zip`)
- **Основание:** продолжение S4 по указанию владельца (следующий инкремент после версионных смет): протоколы диагностики M2 §10.10/§11.6 и переход `CompleteDiagnosis` с финальной диагностикой и сметой `PendingApproval`.
- **Статус:** кандидат на ревью; **не v1.0.0**; S4 формально не закрыт; G9 (D-09) остаётся открытым.

## 1. Что добавлено

### 1.1. Доменная модель `Diagnostic` (M2 §10.10, ER §6.1/§6.4)

- `Diagnostic` (`src/ServiceFlow.Domain/Operations/Diagnostic.cs`): `WorkOrderId`, `AuthorId`, `FaultCategory`, `Conclusion`, `Complexity`, `EstimatedHours` (nullable, `>= 0`), `IsFinal`, `CreatedAt`.
- `Create` допускает пустые категорию/заключение у черновика (DG-05/DG-06 — предложения, применяются к финалу); `Finalize` может задать/исправить содержимое и фиксирует протокол: после фиксации запись неизменяема (DG-03), повторная финализация → 409. Без заключения или категории финализация невозможна (DG-05/DG-06).
- Иных мутаторов у финального протокола нет (DG-03). Прежний `POST /work-orders/{id}/diagnosis` и `WorkOrder.CompleteDiagnosis(diagnosis, laborCost, partsCost)` не изменены.

### 1.2. Persistence (миграция 19)

- Миграция `20261217154131_S42DiagnosticPersistence` (Designer + snapshot): таблица `diagnostics`.
- Ограничения: `ck_diagnostics_final_content` (непустые `fault_category` и `conclusion` при `is_final = true`), `ck_diagnostics_estimated_hours_non_negative`; FK `RESTRICT`: `work_order_id → work_orders`, `author_id → users`.
- Индексы: `ix_diagnostics_work_order_id`, `ix_diagnostics_author_id`, `ux_diagnostics_final_per_work_order` (partial unique `(work_order_id) WHERE is_final = true`, DG-02).
- `Id` — `ValueGeneratedNever`; `Down` удаляет таблицу.

### 1.3. Application и API

- `OperationsService`: `GetDiagnosticsAsync`, `GetDiagnosticAsync`, `AddDiagnosticAsync`, `FinalizeDiagnosticAsync`, `CompleteDiagnosisFromProtocolAsync`.
- Применение блокировок: `AddDiagnostic`/`FinalizeDiagnostic` сначала блокируют корень `WorkOrder`, затем (для Finalize) строку `Diagnostic`; `CompleteDiagnosisFromProtocolAsync` — `ServiceRequest → WorkOrder`.
- `AddDiagnosticAsync`: только заказ в `Diagnosis`, без существующего финала (DG-02/DG-03), автор — `RequireUser()`, доступ — `EnsureTechnicianMayActOn` (G15-X11).
- `FinalizeDiagnosticAsync`: только заказ в `Diagnosis`, отсутствие другого финального протокола, причина отказа/содержимое — по доменным правилам.
- `CompleteDiagnosisFromProtocolAsync`: заказ `Diagnosis`; требует финальный протокол и последнюю версию сметы в `PendingApproval`; заказ → `AwaitingApproval` (текст диагностики = заключение финального протокола), заявка → `WaitingCustomer`, стоимости не выдумываются (`ApplyApprovedEstimate` остаётся за утверждением сметы), пара статусов проверяется `EnsureStatusPairAllowed`.
- Маршруты `/api/v1`: `GET/POST /work-orders/{id}/diagnostics`, `GET /diagnostics/{id}`, `POST /diagnostics/{id}/finalize`, `POST /work-orders/{id}/diagnosis/complete`.
- Аудит: `diagnostic.added`, `diagnostic.finalized`, `workorder.diagnosis.completed` (+ синхронизация статуса заявки); события `DiagnosticAdded`, `DiagnosticFinalized`, `DiagnosisCompleted`, `WorkOrderStatusChanged`, при изменении заявки — `ServiceRequestStatusChanged`.

### 1.4. Тесты

- Unit `tests/ServiceFlow.UnitTests/Operations/DiagnosticDomainTests.cs` (5 фактов): создание и нормализация, валидация id/часов/длин, требования финализации (заключение и категория), заполнение при финализации и read-only после, отрицательные часы.
- Integration `tests/ServiceFlow.IntegrationTests/Operations/DiagnosticProtocolIntegrationTests.cs` (2 факта): черновики и финализация через HTTP, второй финальный протокол и повторная финализация → 409, новый черновик после финала → 409, `diagnosis/complete` без финала/без сметы/с неподтверждённой сметой → 409, успешное завершение (`AwaitingApproval`, заявка `WaitingCustomer`, стоимости 0), список/детали, аудит/outbox, прямой SQL 23505 на второй финал, чужой техник → 403; отдельный тест финализации пустого черновика с дописыванием содержимого.
- `PostgreSqlMigrationTests`: 19 миграций, `diagnostics` существует.

### 1.5. Документация

- `docs/api.md` — раздел «Diagnostic protocols (S4.2)».
- `docs/database.md` — таблица `diagnostics` и миграция `20261217154131_S42DiagnosticPersistence`.
- `README.md` / `README.ru.md` — отмечен S4.2; открытые пункты не закрывались.

## 2. Проверки r70

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (19 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **54/54 passed** (r69: 49; +5) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **264/264 passed** (r69: 262; +2) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 181 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |
| Python / frontend | не перепроверялись (код не менялся) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись (SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся; G7b не принят; CAT-03 вне v1; открытые gates не менялись.
- Миграций 19 (новая `S42DiagnosticPersistence`); `Down` удаляет только `diagnostics`.
- Прежние `POST /work-orders/{id}/diagnosis` с `laborCost`/`partsCost` и версионные сметы r69 не изменены.
- Git, CI, Production и внешние системы не затрагивались.

## 4. Остаётся

- S4: матрица конкурентных тестов 40001/40P01, демо-сценарий S4.7; решение G9 (D-09).
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a); S7: durable outbox/1C-компенсация отмены.
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
