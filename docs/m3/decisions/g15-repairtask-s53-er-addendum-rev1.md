# G15 — S5.3 RepairTask: ER addendum и решение владельца по входным условиям (rev 1)

- **Дата:** 2026-12-17
- **Gate:** G15 (rev 11 — Accepted, дополнение `s0-decision-register-addendum-g15.md` от 2026-12-12)
- **Статус:** Accepted (решение владельца от 2026-12-17, см. §1)
- **Основание:** ответ владельца на два вопроса S5.3: (1) «Открыть S5.3 сейчас», (2) «RepairTask-Key (Рекомендуется)». G15 rev 11 §5.4, §5.5.1, §6, §8 п. 7 и 12.
- **Граница:** документ фиксирует (а) открытие S5.3 без ожидания G8, (б) механизм идемпотентности `AddRepairTask` (RepairTask-Key), (в) узкий ER-addendum к `REPAIR_TASKS`. G15 rev 11 и его базовый файл не переписываются; остальные gates (G4, G6a, G6b, G7b, G8, G9, G10, G11, G12b, G13) этим документом не закрываются.

## 1. Решения владельца (2026-12-17)

| Вопрос | Решение | Следствие |
| --- | --- | --- |
| G8 (D-07/D-08: буферы, travel time, межфилиальные правила, пересечения WorkLog) и S5.3 | **Открыть S5.3 сейчас**: baseline `RepairTask` по G15 rev 11 реализуется без правил расписания и пересечений WorkLog | G8 остаётся открытым для S5.4; S5.3 не содержит буферов, travel time, межфилиальных расчётов и проверки пересечений WorkLog; дополнение G15 трактуется как разрешение частичного открытия S5.3 по решению владельца |
| Идемпотентность `AddRepairTask` | **RepairTask-Key**: отдельный заголовок `RepairTask-Key`, колонка `client_key` + `request_fingerprint`, UNIQUE `(work_order_id, client_key)`; повтор с тем же содержимым — 200 и существующая задача без второй записи аудита/outbox; другое содержимое — 409 `REPAIR_TASK_KEY_CONFLICT` | G5 `Idempotency-Key` на `AddRepairTask` не расширяется; заголовок без значения/невалидный → 400; заголовок необязателен (без него — обычный create) |

## 2. ER-addendum (rev 5.2.3, §4.4.2 `docs/er-diagram.md`)

Миграция `20261217164000_S53RepairTaskPersistence`:

- `repair_tasks`: `id uuid PK`, `work_order_id uuid NOT NULL FK → work_orders(id) RESTRICT`, `description text NOT NULL`, `planned_hours numeric(10,2) NOT NULL`, `actual_hours numeric(10,2) NULL`, `status varchar(32) NOT NULL`, `created_at timestamptz NOT NULL`, `client_key varchar(128) NULL`, `request_fingerprint varchar(64) NULL`.
- CHECK: `ck_repair_tasks_status` (`PLANNED`,`IN_PROGRESS`,`COMPLETED`,`CANCELLED`), `ck_repair_tasks_planned_hours` (`>= 0`), `ck_repair_tasks_actual_hours` (`IS NULL OR >= 0`), `ck_repair_tasks_description_not_empty` (unicode `btrim <> ''`), `ck_repair_tasks_client_key` (пара ключ/отпечаток либо оба NULL; `char_length(client_key) BETWEEN 1 AND 128`; `char_length(request_fingerprint) = 64`).
- UNIQUE partial `ux_repair_tasks_work_order_client_key (work_order_id, client_key) WHERE client_key IS NOT NULL`; индекс `ix_repair_tasks_work_order_id`.

## 3. Доменные команды и API (G15 §5.4)

| Команда | Из → В | Кто | Причина | Предусловия WorkOrder |
| --- | --- | --- | --- | --- |
| `AddRepairTask` | — → `PLANNED` | назначенный Technician, Dispatcher, Admin | нет | не `QUALITY_CHECK`/`COMPLETED`/`DELIVERED`/`CANCELLED`/`REJECTED` |
| `UpdateRepairTask` | `PLANNED` → `PLANNED` | то же | нет | то же |
| `StartRepairTask` | `PLANNED` → `IN_PROGRESS` | только назначенный Technician | нет | `IN_PROGRESS` (в `REWORK` — после `StartRework`) |
| `CompleteRepairTask` | `IN_PROGRESS` → `COMPLETED` | только назначенный Technician | нет | `IN_PROGRESS` (в `REWORK` — после `StartRework`) |
| `CancelRepairTask` | `PLANNED`/`IN_PROGRESS` → `CANCELLED` | Dispatcher, Manager, Admin | обязательна (1..1000) | не закрытый/не quality-статус |

- `COMPLETED`/`CANCELLED` терминальны; `PLANNED → COMPLETED` запрещён; повтор команды → 409 с `current_status`/`expected_target_status`/`allowed_commands` в тексте, без второго эффекта и аудита.
- `CompleteWorkOrder` (→ `QUALITY_CHECK`), `PassQualityCheck` (→ `COMPLETED`), `Deliver` (→ `DELIVERED`) отклоняются при открытых `RepairTask` (G15-X7).
- `CancelWorkOrder` (человеческий и системный) и `DeclineRepair` (`WORK_ORDER_REJECTED`) отменяют открытые задачи в той же транзакции системной командой `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED`; аудит — от `SystemActor.UserId` с `system_code`.
- Маршруты: `GET /api/v1/work-orders/{id}/repair-tasks`, `GET /api/v1/repair-tasks/{id}`, `POST …/repair-tasks` (заголовок `RepairTask-Key`), `PUT /api/v1/repair-tasks/{id}`, `POST …/start`, `POST …/complete`, `POST …/cancel`.

## 4. Что остаётся открытым

- G8 (D-07/D-08) — S5.4: буферы, travel time, межфилиальные правила, пересечения WorkLog, `ScheduleAfterParts`.
- G9 — сметы: валюта, налоги, `valid_until`, пересогласование.
- G4/G6a (S6/S7), G7b/G10/G11/G13 (S8), G6b/G12b (S10), S9, P0–P4.
- `RepairTask.assigned_user_id` не вводится: авторизация по `WorkOrder.technician_id` (G15-X11).
