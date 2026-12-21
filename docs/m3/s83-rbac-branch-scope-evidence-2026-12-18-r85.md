# ServiceFlow r85 — S8.3 RBAC and branch scope (G7b)

- **Ревизия:** r85 (review candidate), 2026-12-18
- **База:** r84 (`A:\serviceflow-platform-v0.1-r84-2026-12-18.zip`)
- **Основание:** план владельца после r84; решение владельца 2026-12-18 по G7b (`docs/m3/decisions/owner-gate-decisions-2026-12-18.md`): роли на маршрутах + область видимости по филиалу, фильтрация списков, запрет доступа к чужим филиалам.
- **Статус:** кандидат на ревью; **не v1.0.0**. Миграций нет (26).

## 1. Что добавлено

### 1.1. Определение области филиалов

- `IOperationsRepository.GetAccessibleBranchIdsAsync(userId)` — объединение домашнего филиала (`users.branch_id`) и строк `user_branch_access.branch_id`.
- `OperationsService.GetStaffBranchScopeAsync`: `null` для не-staff и `Administrator`; пустой массив, если у пользователя нет `UserId`; иначе список доступных филиалов.
- `EnsureBranchAccessAsync(branchId)` — проверка филиала сущности.
- `EnsureWorkOrderBranchAccessAsync(workOrderId)` — филиал заказа через `service_requests.branch_id`.
- `EnsureCustomerBranchAccessAsync(customerId)` — филиал клиента (для команд оборудования).

### 1.2. Фильтрация списков и точечных чтений

- Репозиторий: параметр `branchIds` добавлен в `GetCustomersAsync`, `GetAssetsAsync`, `GetServiceRequestsAsync`, `GetWorkOrdersAsync`, `GetTechniciansAsync`, `GetAppointmentsAsync`, `GetWorkLogsAsync`, `GetRepairTasksAsync`, `GetReservationsAsync`, `GetDashboardAsync`.
- Сервис: scope передаётся во все перечисленные списки и в `GetDashboardAsync`; точечные чтения (`GetCustomerAsync`, `GetContactsAsync`, `GetAssetAsync`, диагностика, назначения, журналы работ, задачи ремонта, оценки, резервы) проверяют филиал. Для Customer-only чтение смет проверяется по членству в клиенте (`HasCustomerMembershipAsync`).

### 1.3. Проверки филиала в командах записи

- Клиенты и контакты: `CreateContactAsync`, `SetPrimaryContactAsync`, `DeactivateContactAsync`, `UpdateCustomerAsync`, `DeactivateCustomerAsync`, `ReactivateCustomerAsync`, `ArchiveCustomerAsync`, `CreateCustomerAsync` (домашний филиал).
- Оборудование: `CreateAssetAsync`, `UpdateAssetAsync`, `MarkAssetOutOfServiceAsync`, `ReturnAssetToServiceAsync`, `RetireAssetAsync`, `ArchiveAssetAsync`.
- Заявки: `CreateServiceRequestAsync`, `AcceptServiceRequestAsync`, `RejectServiceRequestAsync`, `CloseServiceRequestAsync`, `ReopenServiceRequestAsync`, `TransitionRequestAsync` (triage/start/resolve).
- Заказ-наряды: `CreateWorkOrderAsync`, `CompleteDiagnosisFromProtocolAsync`, `TransitionWorkOrderCoreAsync`, `ScheduleWorkFromAppointmentAsync`, `CancelWorkOrderCoreAsync` (для SYSTEM актора scope `null` — проверка не применяется), `AddRepairTaskWithReplayAsync`, `UpdateRepairTaskAsync`, `StartRepairTaskAsync`, `CompleteRepairTaskAsync`, `CancelRepairTaskAsync`, `AddDiagnosticAsync`, `FinalizeDiagnosticAsync`, `CreateAppointmentAsync`, `RescheduleAppointmentAsync`, `CancelAppointmentAsync`, `StartWorkLogAsync`, `StopWorkLogAsync`, `ReservePartAsync` (первая и финализирующая транзакции), `ReleaseReservationAsync`.
- Сметы: `CreateEstimateDraftAsync`, `SetEstimateTermsAsync`, `AddEstimateItemAsync`, `RemoveEstimateItemAsync`, `SubmitEstimateAsync`, `ApproveEstimateVersionAsync`, `RejectEstimateVersionAsync`, `DeclineRepairAsync`.
- Глобальные данные без фильтра по филиалу: каталог запчастей `/parts` (создание — Administrator), журнал аудита `/audit` (Administrator/Manager), уведомления — по получателю.

### 1.4. Документация и тесты

- Новый `docs/access-control.md`: модель ролей, правила области филиалов, матрица маршрутов и ролей, перечень глобальных данных.
- Новый `tests/ServiceFlow.IntegrationTests/Operations/BranchScopeWriteIntegrationTests.cs` (2 `[PostgresFact]`): запрет записи в чужой филиал (клиент, оборудование, заявка, старт диагностики, назначение, отмена, резерв, чтение смет) → 403 без побочных эффектов и обращений к складу; положительные сценарии для своего филиала и после явного `user_branch_access`.
- `RepairTaskConcurrencyIntegrationTests`, `TechnicianAuthorizationIntegrationTests`: сиды пользователей дополнены `branch_id` (staff без филиала не имеет области видимости).
- Обновлены `docs/m3/implementation-roadmap.md` и `docs/m3/gates-status-2026-12-17-r77.md` §12.

## 2. Проверки r85

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (26 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **78/78 passed** (без изменений) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **298/298 passed** (r83: 296; +2 `BranchScopeWriteIntegrationTests`) |
| Integration без `SERVICEFLOW_CONNECTION` | 89 passed, 209 skipped, 0 failed |
| Новый класс `BranchScopeWriteIntegrationTests` | 2/2 passed |

## 3. Инварианты

- Новых миграций нет (26), схема БД не менялась.
- Принятые G5-документы и контракт OpenAPI (88 путей / 105 операций) не менялись.
- G7b закрыт по коду; формальное принятие r85 — отдельно.
- Открытые gates: G4/G6a — Proposed (r80), G8, G10, G11, G13, G6b, G12b.

## 4. Остаётся

- S8.5 вложения (G10), S8.6 retention `audit_logs` (G11) и обезличивание ПДн (G13).
- S5.4 расписание по G8.
- S6/S7.3 интеграция с 1С по контракту rev1 (r80) на mock.
- S10 analytics, Docker Compose, CI, E2E, демо-данные (G6b/G12b).
- S9 frontend шести ролей и PWA; P0–P4; Release v1.0.0.
