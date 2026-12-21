# ServiceFlow r58 — M2 composite, G15-X11 и сага резервирования

- **Ревизия:** r58 (кандидат на ревью), 2026-12-16
- **База:** r57 — `A:\serviceflow-platform-v0.1-r57-2026-12-16.zip`, 1 923 875 байт, SHA-256 `7147d6f759e53dcdb718ae6aca6f678f52ebc039fc3977d29175ecbb0e45b15e`
- **Отчёт-основание:** `serviceflow-platform-r57-review.md`, SHA-256 `7e4129a5728b0639bdc14bab7490ad08b8ad16c99fb3f1317a9e2b305e7c2731`
- **Назначение:** устранить критические дефекты r57 №1 (M2 composite), №2 (technician identity), №4 (reservation/cancellation race), закрыть G15-X11 и подтвердить r57 фактическими прогонами .NET 10 + PostgreSQL 18.1.
- **Статус:** кандидат; **не v1.0.0**; формальные статусы этапов не изменялись.

## 1. Проверка r57 в среде .NET 10 + PostgreSQL 18.1

- r57: `dotnet build -c Release` — 0 предупреждений / 0 ошибок; unit — 35/35; integration — 233 теста, из них 2 падения: `G5HomeBranchTests.Customer_contact_endpoint_is_not_mapped_in_production_with_flag_disabled` и `..._with_flag_enabled`.
- Причина: новый Production-запрет `Database:AutoMigrate=true` (r57), а тестовый harness `G5HttpHarness.CreateAsync(environmentName: "Production")` не применял миграции до старта приложения.
- Исправлен только тестовый код `tests/ServiceFlow.IntegrationTests/Idempotency/G5HttpHarness.cs`: для окружения `Production` схема мигрируется до создания `WebApplicationFactory`, в конфигурации фабрики `Database:AutoMigrate=false`. Продуктовый запрет не ослаблен.
- После правки r57 (без изменений продукта): unit 35/35, integration 233/233, без `SERVICEFLOW_CONNECTION` 83 passed / 150 skipped / 0 failed. Два новых row-lock теста r57 выполнены и проходят.

## 2. Изменения r58

### 2.1. M2 composite «Приём заказа» (M2 §11.5, §11.8, §12.2–12.4; G15-X10)

- `POST /api/v1/work-orders` принимает `{ serviceRequestId, technicianId }` и одной локальной транзакцией выполняет `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`:
  - блокировки: Customer → ServiceRequest → Asset (ранее принятый расширенный порядок; новый WorkOrder создаётся в этой же транзакции);
  - архивный Customer — 409; `Customer.INACTIVE` — разрешён (G15-X10); `ServiceRequest` только `Triaged`; уже есть активный WorkOrder — 409; архивный или `RETIRED` Asset — 409; `OUT_OF_SERVICE` допускается;
  - техник: `users.status = ACTIVE`, роль `TECHNICIAN` (`user_roles` → `roles.code`), активное подразделение заказа, доступ через `users.branch_id` или `user_branch_access`; иначе 409; проверка выполняется в той же транзакции под блокировкой;
  - домен: `WorkOrder.AssignTechnician(technicianId, displayName)` (без смены статуса; терминальные статусы отклоняются), затем `ServiceRequest.Accept()`;
  - до commit проверяется пара статусов по матрице M2 §12.3 (`EnsureStatusPairAllowed`); после commit `ServiceRequest = Accepted`, `WorkOrder = Draft` с назначенным техником;
  - аудит: `workorder.created`, `workorder.technician_assigned`, `request.accepted`; outbox: `WorkOrderCreated`, `TechnicianAssigned`, `ServiceRequestStatusChanged`.
- `POST /api/v1/requests/{id}/accept` больше не принимает заявку без активного заказа с назначенным техником (M2 §11.4).
- Добавлен `GET /api/v1/technicians?branchId=` (StaffRoles) — активные пользователи с ролью Technician и доступом к подразделению; используется интерфейсом и тестами.
- Frontend: выбор техника из `/api/v1/technicians`; кнопка «Create order & accept» отправляет `technicianId`; `Schedule` использует назначенного технику заказа вместо `crypto.randomUUID()` / `Demo Technician`.

### 2.2. G15-X11 — Technician действует только по назначенному заказу

- `TransitionWorkOrderAsync` вызывает `EnsureTechnicianMayActOn(order)`: Administrator/Dispatcher проходят; Technician — только при `work_orders.technician_id = actor_user_id`; иначе `ForbiddenOperationException` → HTTP 403 `forbidden` (`ExceptionHandlingMiddleware`).

### 2.3. Сага резервирования и отмены запчастей (M2 §12.7; review r57 дефект №4)

- Домен: `ReservationStatus.Cancelled`; `PartReservation.MarkCancelled(reason)` (`Pending`/`Failed` → `Cancelled`, идемпотентно; `Reserved` и др. отклоняются); `PartReservation.TryMarkCancellationRelease(externalReservationId, reason)` (`Pending` → `PendingRelease` при позднем подтверждении 1С); `WorkOrder.Cancel` отклоняет и терминальный `Rejected`.
- Репозиторий: `GetReservationForWorkOrderPartForUpdateAsync` (последний резерв WO+part под `FOR UPDATE`), `LockReservationsForWorkOrderAsync` (`ORDER BY created_at, id FOR UPDATE`); `ReloadAsync` после `FOR UPDATE` в `LockServiceRequestAsync`, `LockWorkOrderAsync`, `GetReservationForUpdateAsync` — исключает использование устаревшего tracked-снимка после ожидания блокировки.
- `ReservePartAsync`:
  - tx1 (WorkOrder → PartReservation): заказ не закрыт (`Cancelled`/`Delivered`/`Rejected`), проверка существующего резерва, создание `Pending` либо переиспользование `Pending`; `Reserved` — ранний возврат; `PendingRelease`/`ReleaseFailed` — 409; `Failed`/`Released`/`Cancelled` — новая попытка;
  - внешний вызов 1С — вне транзакции, `request_id = sf-{workOrderId}-{partId}-{reservationId}`;
  - tx2 (WorkOrder → PartReservation): перепроверка под блокировками. Если резерв уже `Cancelled` (отмена заказа во время вызова 1С) и пришло `reserved` — статус остаётся `Cancelled`, внешний резерв освобождается после commit, `parts_cost` не начисляется; если заказ закрыт при `Pending` и 1С подтвердила — `Pending → PendingRelease` с последующим освобождением; если 1С отказала при `Pending` — `Cancelled`; иначе `Reserved`/`Failed`, `parts_cost`, `PartReserved`.
- Конкурентные `ReservePartAsync` сериализуются на блокировке WorkOrder: создаётся один `Pending`-резерв, оба вызова используют один и тот же `request_id`, `parts_cost` начисляется один раз.
- `CancelWorkOrderAsync`: одна транзакция — блокировка WorkOrder → всех его `part_reservations`; `Pending → Cancelled`, `Reserved → PendingRelease`; аудит `part.reservation.cancelled`, `part.reservation.release_requested`, `workorder.cancelled`; outbox `WorkOrderStatusChanged`, `WorkOrderCancelled`. После commit — освобождение через 1С вне транзакции: успех → `Released` (`part.reservation.released`), ошибка → `ReleaseFailed` (`part.reservation.release_failed`, повтор через `POST /api/v1/reservations/{id}/release`).
- `ReleaseReservationAsync`: tx1 — `FOR UPDATE` на резерве; `Released`/`Cancelled` — идемпотентный no-op; `Pending`/`Failed` — 409; `Reserved`/`ReleaseFailed` → `PendingRelease`; внешний вызов вне транзакции; финализация под `FOR UPDATE` → `Released`, при ошибке → `ReleaseFailed`.
- Позднее подтверждение после отмены: аудит `part.reservation.late_release_requested` → `late_released` / `late_release_failed`; `CANCELLED` остаётся терминальным.

## 3. Тесты

- Новые: `PartsReservationSagaIntegrationTests` (5: блокировка WorkOrder при Reserve, конкурентные Reserve с одним `request_id` и одним списанием стоимости, компенсация при отмене заказа, `ReleaseFailed` + повтор Release, позднее подтверждение после отмены), `TechnicianAuthorizationIntegrationTests` (2: назначенный/чужой/администратор; заказ без техника).
- Изменены: `CustomerProfileIntegrationTests` (композитный сценарий; G15-X10 для `INACTIVE`; архивный Customer, архивный/`RETIRED` Asset; неизвестный/неактивный/без роли/чужого филиала техник; `GET /technicians`), `CustomerConcurrencyIntegrationTests` (ожидание блокировки Customer композитом и успех для `INACTIVE`; конкурентное создание заказа — ровно один активный), `OperationsLifecycleTests` (+2 unit: `AssignTechnician`; отмена и позднее освобождение резерва), `G5HttpHarness` (Production-миграции до старта приложения).
- Итоги r58: build Release — 0 предупреждений / 0 ошибок; unit — 37/37; integration — 242/242 (PostgreSQL 18.1, `127.0.0.1:55432`); без `SERVICEFLOW_CONNECTION` — 83 passed / 159 skipped / 0 failed; Python: `analytics/tests/test_metrics.py` 5 passed, `onec-mock/tests` 3 passed.

## 4. Инварианты

- Шесть принятых G5-документов не изменялись; SHA-256 в r58:
  - `g5-idempotency-decision-rev12.md` — `fc4c0095906407535293048fa5d1a46104c2fb85ee62c9b5d199ea23e9d2d894`
  - `g5-idempotency-implementation-spec-rev13.md` — `04e49f9d661ba045c6ecd6d9034d87b023d5eca7857c9578042623c3d67c1eb4`
  - `g5-idempotency-er-extension-proposal-rev13.md` — `01ca9725a125ad6534b5c6e8f2a7e2fe8c7e9f61e7bc1bf117d4acf3a9a42816`
  - `g5-idempotency-acceptance-criteria-rev13.md` — `008d00fdaf13a87201e23c28f6de80b5045dcd4e3d32a1ebc3cc8b932a241466`
  - `g5-persisted-users-branches-plan-rev7.md` — `d4cf5311a7de993f8c505d55063600bbe7f821f34bd984a1a782b9febabbb8c9`
  - `s0-decision-register-addendum-g5-rev1.md` — `414740f14842d087c9f096c74d821f07e2c15c5271c857a932a068e99f7339e4`
- Миграций не добавлялось (13 миграций, как в r57); схема БД не менялась.
- Gate R1 закрыт: `POST /api/v1/assets` → 403 `gate_r1_not_passed`.
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся. G7b не принят; CAT-03 вне v1.
- Горизонтальные целостность/сборка проверены локально; Git, CI, Production и внешние системы не затрагивались.

## 5. Открыто (не входит в r58)

- G14 — формат номеров `ServiceRequest.number` / `WorkOrder.number` (решение не принято; не изменялось).
- Версионные `Estimate`/`EstimateItem` и полная диагностика (G1/G9).
- S5: `Appointment`, `WorkLog`, `RepairTask` (G8, G15 RepairTask, G16).
- S6: реальный контракт 1С (G2, G4, G6a); S7: полная отмена с `cancel_initiator`/`cancel_reason_code` и синхронизацией статуса `ServiceRequest`.
- S8: полная RBAC G7b, уведомления, вложения G10, retention G11/G13.
- S9: PWA/ролевые интерфейсы/тесты; фронтенд-сборка в среде не запускалась (нет `node_modules`).
- S10: G6b/G12b; P0–P4 — публичный сайт/демо.
