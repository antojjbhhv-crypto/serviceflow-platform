# ServiceFlow — сводка статусов gates (2026-12-17, r77)

- **Назначение:** единая точка правды о состоянии решений G1–G16 и входных условиях этапов; устраняет расхождение «G15 не принят» vs `s0-decision-register-addendum-g15.md`.
- **Основание:** `docs/m3/s0-decision-register.md` r2 (не изменялся), дополнения `docs/m3/s0-decision-register-addendum-*.md`, `docs/m3/decisions/*`, фактические релизы r68–r76.
- **Граница:** документ ничего не принимает и не отменяет; решения владельца фиксируются в addendum. Здесь только сводка.

## 1. Текущий статус решений

| Gate | Суть | Статус | Влияние на r76+ |
| --- | --- | --- | --- |
| G1 | ER §6.3: граница составного use case | Принято (S0); use-case реализован | S4 baseline работает |
| G2 | Отмена/компенсация PartReservation | Принято (S0); staff-ветки и SYSTEM-актор реализованы (r67–r68) | durable-компенсация через 1С — G4/G6a |
| G3 | Активность EquipmentCategory/Model | Принято + ER-ревизия | Активно в коде |
| G4 | Реальный HTTP-контракт 1С | **Отложено; внешний вход** | S6 заблокирован; mock не закрывает G4 |
| G5 | Idempotency-Key | Принято (6 документов, неизменны) | Работает |
| G6a | Доставка/обработка событий 1С | Открыто вместе с G4 | S6/S7 заблокированы |
| G6b | Аналитический current-state/витрины | Отложено | S10 заблокирован |
| G7b | Полная RBAC-матрица и филиалы | Отложено | S8 (остальная часть) заблокирован |
| G8 | D-07/D-08: буферы, travel time, межфилиальные назначения, пересечения WorkLog | Отложено до S5 | S5.4 и `ScheduleAfterParts` заблокированы; пересечения WorkLog в S5.2 не проверяются |
| G9 | D-09: `valid_until`, налоги, валюта, пересогласование | Отложено до S4 | Версионные сметы S4.1 реализованы (r69); полная часть G9 открыта |
| G10 | Вложения (allowlist, лимиты, malware, grace) | Отложено | S8.5 заблокирован |
| G11 | Retention и политика аудита | Отложено | S8.6/S10 частично |
| G12b | Hosting/инфраструктура выпуска | Отложено | S10 заблокирован |
| G13 | D-14: персональные данные | Отложено | S8.6 заблокирован |
| G14 | Формат бизнес-номеров | Принято (r63) | `SR-/WO-YYYY-NNNNNN` |
| G15 | Модели статусов Customer/Asset/RepairTask | **Принято: G15 rev11, дополнение `docs/m3/s0-decision-register-addendum-g15.md` (2026-12-12)** | S2/S5.3: G15 больше не блокирует. Для S5.3 остаются **G8** и **отдельное решение по идемпотентности `AddRepairTask`** (G5 на эту create-команду не расширяется) |
| G16 | `WorkLog.minutes`/`ended_at` nullable и закрытие записи | **Принято + ER addendum rev1 (r76)** | S5.2 реализован (r76) |

## 2. Примечание о «противоречии» G15

- Решение **принято** 2026-12-12 дополнением `s0-decision-register-addendum-g15.md`: «G15 — Accepted, rev11». Дополнение прямо требует: базовый `s0-decision-register.md` r2 и файл `g15-status-models-decision-rev11.md` не переписывать; статус фиксируется дополнением.
- Файл `g15-status-models-decision-rev11.md` сохраняет исторические строки «Решение: не принято» и «G15 не закрыт» — это состояние на момент его подготовки, а не текущий статус. Переписывать файл нельзя (условия дополнения).
- Формулировка в evidence r75 «G15 не принят» была ошибочной и исправлена в r77 (corrigendum в `s8-notifications-evidence-2026-12-17-r75.md`).
- Единственный правильный источник статуса — дополнение, а не заголовок файла решения.

## 3. Входные условия S5.3 RepairTask (после r76)

| Условие | Состояние | Комментарий |
| --- | --- | --- |
| G15 rev11 (статусы `PLANNED`/`IN_PROGRESS`/`COMPLETED`/`CANCELLED`, переходы `AddRepairTask`, `StartRepairTask`, `CompleteRepairTask`, `CancelRepairTask`) | Принято | Реализация по rev11 |
| G16 (WorkLog) | Реализовано в r76 | Не блокирует |
| G8 (D-07/D-08) | Отложено | Блокирует S5.3 согласно дополнению G15; нужно решение владельца: либо явное частичное открытие S5.3 без правил расписания/пересечений WorkLog, либо ожидание G8 |
| Идемпотентность `AddRepairTask` | Отдельного решения нет | Дополнение G15: обязательно условие входа; G5 на `AddRepairTask` не расширяется. Нужно решение владельца (например, естественный ключ-дедупликация или запрет повтора по (work_order_id, description, planned_hours) — требуется явный выбор) |

## 4. Что уже реализовано (r68–r76)

- r68: SYSTEM-актор и `CancelWorkOrderBySystemAsync`; r69: S4.1 версионные сметы; r70: протоколы диагностики; r71: retry 40001/40P01, матрица пар, гонка согласования; r72: demo-сценарий S4.7; r73–r74: S5.1 Appointment + `ScheduleWork`; r75: S8.1 уведомления; r76: S5.2 WorkLog (G16).
- Миграций: 22. Тесты на r76: unit 68/68, integration 275/275 (PostgreSQL 18.1), noconn 83/192/0.

## 5. Обновление r78 (S5.3 RepairTask, 2026-12-17)

- Решение владельца от 2026-12-17: (1) S5.3 открыт сейчас — baseline RepairTask по G15 rev11 без правил расписания и пересечений WorkLog; G8 остаётся открытым для S5.4; (2) идемпотентность `AddRepairTask` — заголовок `RepairTask-Key` (16..128 видимых ASCII, кроме запятой), колонки `client_key`/`request_fingerprint`, UNIQUE `(work_order_id, client_key) WHERE client_key IS NOT NULL`; повтор с тем же содержимым — 200 и существующая задача, другое содержимое — 409. G5 `Idempotency-Key` не расширяется.
- Документ решения: `docs/m3/decisions/g15-repairtask-s53-er-addendum-rev1.md`; ER §4.4.2 (rev 5.2.3).
- Реализация: r78 (миграция `20261217164000_S53RepairTaskPersistence`, 23 миграции).
- Статусы gates не изменились: G8/G9/G4/G6a/G6b/G7b/G10/G11/G12b/G13 открыты; G15/G16 приняты и реализованы.

## 6. Обновление r79 (G9 — правила смет / S4.5, 2026-12-17)

- Решение владельца от 2026-12-17 (docs/m3/decisions/g9-estimate-rules-decision-rev1.md): валюта — на уровне версии сметы, по умолчанию **EUR** (проект готовится для Германии); allowlist RUB, USD, EUR, CNY, KZT, BYN, UAH, TRY, GBP; налог на уровне версии (	ax_rate 0..100, 	ax_amount = round(total * tax_rate / 100, 2), 	otal_with_tax = total + tax_amount); alid_until проверяется при согласовании (409 ESTIMATE_EXPIRED); пересогласование — через отказ/отклонение, EST-11 сохраняется.
- Реализация: r79 (миграция 20261217183500_S45EstimateTerms, 24 миграции; ER §4.4.3 rev 5.2.4; команда PUT /api/v1/estimates/{id}/terms; расширение POST /work-orders/{id}/estimates).
- G9 закрыт по коду; формальное принятие r79 — отдельно. Статусы остальных gates не изменились: G8/G4/G6a/G6b/G7b/G10/G11/G12b/G13 открыты.

## 7. Обновление r80 (проект контракта 1С, 2026-12-17)

- Подготовлен проект HTTP-контракта ServiceFlow ↔ 1С (docs/m3/decisions/g4-onec-http-contract-rev1.md, rev 1): эндпоинты резервирования/сверки/освобождения/номенклатуры/остатков/событий, идемпотентность 
equestId + payloadHash, коды ошибок, список открытых вопросов к владельцу и 1С.
- **G4 и G6a остаются Proposed (не приняты)**; S6/S7 заблокированы до ответа владельца/1С. Код, миграции и mock в r80 не менялись.

## 8. Обновление r81 (S7.1 — причина REWORK, 2026-12-17)

- Решения владельца 2026-12-17: `FailQualityCheck` требует причину (REWORK_REASON_REQUIRED, 1..1000); локальную часть S7 (S7.1/S7.2/S7.4/S7.5) делать сейчас, S7.3 durable-компенсацию через 1С — после G4; проверка качества остаётся за Administrator/Dispatcher (ER «Manager» трактуется как роль, имеющая право подтверждения качества).
- Реализация r81: миграция `20261217185000_S71ReworkReason` (25 миграций), `work_orders.rework_reason` + CHECK `ck_work_orders_rework_reason`, `POST /work-orders/{id}/quality/fail` принимает `{ reason }`, аудит `workorder.quality.rework`, `WorkOrderDto.reworkReason`; ER rev 5.2.5 §4.4.4; M2 §11.6.
- S7.2 (DELIVERED), S7.4 (REOPEN) реализованы ранее (r63–r68); S7.5 — полный сценарий S4/S7 с качеством и повторным открытием покрыт интеграционными тестами (r63/r64/r81).
- G4/G6a остаются Proposed; S6/S7.3 заблокированы.

## 9. Обновление r82 (S8.4 — API hardening, 2026-12-17)

- Реализовано без новых gates (S8.4 не зависит от G7b/G10/G11/G13):
  - `RateLimiting` (`src/ServiceFlow.Api/RateLimiting/ServiceFlowRateLimiting.cs`): глобальный fixed-window лимитер для `/api/*` по id пользователя или IP (по умолчанию 600 запросов / 60 с), отдельная политика `login` по IP (20 / 60 с); `429` в формате `ApiErrorResponse` (`too_many_requests`) с `Retry-After`; `/health*` и `/openapi/*` не лимитируются; `RateLimiting:Enabled=false` отключает лимитер.
  - Health: `/health` и `/health/live` — проверки живучести без зависимостей; `/health/ready` выполняет `DatabaseHealthCheck` (тег `ready`, `SELECT 1`; 200 Healthy / 503 Unhealthy).
  - OpenAPI: `/openapi/v1.json` — полный документ 3.1 на 88 путей / 105 операций (все маршруты `OperationsEndpoints`, `EquipmentEndpoints`, auth, health, openapi); тег, `operationId`, `summary`, `x-allowed-roles`, `security` (`cookieAuth`), path-параметры, `Idempotency-Key` на 9 G5 create-маршрутах, опциональный `RepairTask-Key` на `POST /work-orders/{id}/repair-tasks`, схема `ApiErrorResponse`.
  - Тесты: `ApiContractTests` (+2: валидность/уникальность операций, точное совпадение с `EndpointDataSource`), `RateLimitingTests` (+3), `ApiSmokeTests` (+1: live 200 / ready 503 без БД), `HealthReadinessIntegrationTests` (+1: ready 200 с БД).
- Миграций по-прежнему 25 (схема не менялась); G8/G4/G6a/G6b/G7b/G10/G11/G12b/G13 остаются открытыми; S6/S7.3/S5.4/S8.2/S8.5/S8.6/S9/S10/P0–P4/Release не закрыты.

## 10. Обновление r83 (S8.2 — усиление аудита, 2026-12-18)

- S8.2 выполнен без новых gates (без G11): миграция `20261218032420_S82AuditHardening` (26 миграций) — колонка `audit_logs.request_id varchar(128) NOT NULL DEFAULT ''`; PostgreSQL-функция `prevent_audit_logs_mutation()` и триггер `trg_audit_logs_append_only` (`BEFORE UPDATE OR DELETE ON audit_logs`, `RAISE EXCEPTION ... ERRCODE '55000'`).
- `OperationsService.AuditAsync` заполняет `request_id` из текущего trace id запроса (`Activity.Current?.TraceId`), fallback — новый 32-символьный идентификатор; статусные переходы и аудит RepairTask используют тот же источник; `AuditLogDto`/`GET /api/v1/audit` отдают `requestId`.
- Тесты: новый `AuditHardeningIntegrationTests` (request_id в БД и в API, UPDATE/DELETE по audit_logs → SQLSTATE 55000, запись не изменена); `PostgreSqlMigrationTests` дополнен проверкой колонки и триггера, 26-я миграция в списке. Итог r83: unit 78/78, integration 296/296, без БД 89/207/0.
- G11 (retention audit_logs) остаётся открытым: будущая политика очистки должна явно учитывать триггер append-only (отдельная миграция/механизм).
- Статусы gates не изменились: G4/G6a — Proposed (r80); G8, G7b, G10, G11, G13, G6b, G12b открыты. S8.3/S8.5/S8.6, S5.4, S6/S7.3, S9, S10, P0–P4, Release v1.0.0 не начаты/не закрыты.

## 11. Обновление r84 (решения владельца 2026-12-18 по оставшимся gates, только документация)

Зафиксированы ответы владельца на вопросы по оставшимся gates — `docs/m3/decisions/owner-gate-decisions-2026-12-18.md`:

- **G7b** — Accepted: текущие роли на уровне маршрутов + область видимости по филиалу (домашний филиал + `user_branch_access`; Administrator — все филиалы; Customer — только свой клиент); фильтрация списков и запрет доступа к чужим филиалам; матрица и тесты (S8.3).
- **G10** — Accepted: вложения PDF/PNG/JPEG до 10 МБ, локальное хранилище (`Attachments:StoragePath`), доступ через API с проверкой роли/клиента и аудитом (S8.5).
- **G11** — Accepted: `audit_logs` 24 месяца, очистка старше срока отдельной процедурой с учётом append-only триггера (S8.6).
- **G13** — Accepted: маскирование ПДн и обезличивание клиента по запросу без удаления `audit_logs` (S8.6).
- **G8** — Accepted: буфер 30 мин, travel time 0–60 мин (конфигурируемо), межфилиальные назначения запрещены без `user_branch_access`, пересечения WorkLog не блокируются (S5.4).
- **G4/G6a** — Accepted: `g4-onec-http-contract-rev1.md` (r80) как рабочий контракт; S6/S7.3 реализуются на существующем mock по этому контракту (S6/S7.3).
- **G6b** — Accepted: outbox-события — контракт для analytics worker; витрины MTTR/SLA/загрузка техников по накопленным данным (S10.1).
- **G12b** — Accepted: Docker Compose + GitHub Actions — выпускная среда (S10.3/S10.4).

Статус r84: только документация; код, миграции (26) и тесты не изменялись (r83: build 0/0, unit 78/78, integration 296/296, noconn 89/207/0). Заблокированных gates не осталось — реализация S8.3/S8.5/S8.6/S5.4/S6/S7.3/S10 выполняется следующими инкрементами; S9 и P0–P4 — по плану владельца.

## 12. Обновление r85 (S8.3 — RBAC и филиалы, 2026-12-18)

- Реализована область видимости по филиалу (G7b): доступные филиалы staff-пользователя — домашний `users.branch_id` и строки `user_branch_access`; Administrator видит все филиалы; Customer ограничен своим клиентом (существующие проверки членства/`CustomerAccessPolicy`).
- Чтение: списки `GET /customers`, `/assets`, `/requests`, `/work-orders`, `/technicians`, `/appointments`, `/work-logs`, `/repair-tasks`, `/reservations`, `/dashboard` фильтруются по области; точечные чтения и дочерние ресурсы проверяют филиал (`EnsureBranchAccessAsync`, `EnsureWorkOrderBranchAccessAsync`, `EnsureCustomerBranchAccessAsync`).
- Запись: команды создания и изменения клиентов, оборудования, заявок, заказ-нарядов, смет, диагностики, записей, трудозатрат, задач ремонта, назначений, отмены и резервирования проверяют филиал ресурса; чужой филиал → 403 Forbidden.
- Глобальные данные (не фильтруются по филиалу): каталог запчастей `/parts`, журнал аудита `/audit` (Administrator/Manager), уведомления — по получателю.
- Документация: новый `docs/access-control.md`; тесты: `BranchScopeWriteIntegrationTests` (+2), `RepairTaskConcurrencyIntegrationTests`/`TechnicianAuthorizationIntegrationTests` — сиды с `branch_id`.
- Итог r85: build 0/0, pending model changes — No changes (26 миграций), unit 78/78, integration 298/298, без БД 89/209/0. G7b закрыт по коду; формальное принятие r85 — отдельно. S8.5/S8.6, S5.4, S6/S7.3, S10, S9, P0–P4, Release v1.0.0 не закрыты.

## 13. Обновление r86 (S8.5/S8.6 — вложения, retention, ПДн, 2026-12-18)

- G10: `attachments` (PDF/PNG/JPEG, до 10 МБ, локальное хранилище `Attachments:StoragePath`, API `/api/v1/attachments`, проверка роли/клиента и филиала, аудит загрузки/удаления).
- G11: `audit_logs` 24 месяца; SQL-функция `purge_expired_audit_logs()` (миграция 28) с учётом append-only триггера, hosted-сервис и `POST /api/v1/audit/retention/purge`.
- G13: маскирование ПДн в ответах (роли вне Administrator/Dispatcher) и логах; `POST /api/v1/customers/{id}/anonymize` без удаления `audit_logs`; `customers.anonymized_at/by`.
- Итог r86: build 0/0, unit 83/83, integration 302/302, без БД 89/213/0, 28 миграций, OpenAPI 93 пути / 112 операций. G10/G11/G13 закрыты по коду; формальное принятие r86 — отдельно. S5.4, S6/S7.3, S10, S9, P0–P4 (немецкий язык), Release v1.0.0 не закрыты.


## 14. Итог v1.0.0 (2026-12-18)

- S5.4 (G8): буфер 30 мин + travel time 0–60 (конфигурируемо), межфилиальные назначения по `user_branch_access`, WorkLog-пересечения не блокируются.
- S6/S7.3: 1C-контракт rev1 на mock (идемпотентность, конфликт `payloadHash`, сверка, идемпотентный release, номенклатура, остатки) + pytest 5.
- S9: PWA (manifest, service worker, icon) и ролевая навигация frontend; S10: CSV-экспорт аналитики, CI (backend/frontend/python/docker/gitleaks), Playwright E2E-заготовка, demo-скрипты, backup/restore.
- P0–P4: немецкая публичная страница `website/`, `README.de.md`, `docs/demo-de.md`, 3 SVG-скриншота.
- Проверки: build 0/0, unit 83/83, integration 302/302 (PostgreSQL 18.1), frontend vitest 3/3 + build, analytics pytest 41 passed/1 skipped, onec-mock pytest 5 passed.
- Ограничения: Playwright E2E и Docker-сборки описаны в CI и локально не запускались; v1.0.0 — учебно-портфолио релиз, не production-сертификация.
