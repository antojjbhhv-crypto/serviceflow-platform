# ServiceFlow r63 — G14 business numbers and S3 (ServiceRequests) baseline

- **Ревизия:** r63 (review candidate), 2026-12-17
- **База:** r61 (`A:\serviceflow-platform-v0.1-r61-2026-12-17.zip`)
- **Основание:** прямое указание владельца 2026-12-17 продолжать проект до готовности v1; G14 закрыт документированным решением по умолчанию `docs/m3/decisions/g14-business-number-format-rev1.md`.
- **Статус:** кандидат на ревью; **не v1.0.0**; остальные отложенные gates не менялись.

## 1. G14 — формат бизнес-номеров (решение владельца по умолчанию)

- `ServiceRequest.number` = `SR-{YYYY}-{seq:000000}`, `WorkOrder.number` = `WO-{YYYY}-{seq:000000}` (UTC-год, последовательность с `000001`, глобально на вид сущности и год).
- Аллокация в той же транзакции, что и вставка сущности: `INSERT … ON CONFLICT (entity_kind, year) DO UPDATE SET last_value = last_value + 1 RETURNING last_value` через `OperationsRepository.AllocateBusinessNumberAsync`; конкурентные транзакции сериализуются на строке последовательности; разрывы допустимы, дубли невозможны.
- Уникальность — существующие `UNIQUE (number)`; миграций на `CHECK` формата нет (исторические строки не переписываются).
- Новый доменный `SetNumber` у `ServiceRequest`/`WorkOrder` позволяет применить выделенный номер до вставки в БД (номер участвует в аудите/событиях).
- `Reopen`: номер заявки не меняется, новый заказ получает следующий `WO-…` (зафиксировано в решении G14).
- Миграция 14: `20261217120000_S31BusinessNumberSequences` (таблица `business_number_sequences`: PK `(entity_kind, year)`, CHECK `entity_kind IN ('SR','WO')`, `year 2000–9999`, `last_value >= 0`; Down удаляет таблицу).

## 2. S3 — ServiceRequests (базовые требования Roadmap S3.1–S3.5)

- S3.1 persistence/state machine: существующие статусы и CHECK сохранены; `ServiceRequest.Reject()` теперь допускает только `Triaged → Rejected` (ER §6.1, M2 §11.4) вместо ранее разрешённого `New → Rejected`; остальные переходы без изменений.
- S3.2 Create/Triage/Reject: `POST /api/v1/requests/{id}/reject` теперь принимает обязательное тело `{ "reason": "..." }` (`RejectServiceRequestRequest`); причина обязательна, 1–1000 символов (400), пишется в аудит `request.rejected` с `{"reason": "..."}`; повторный reject → 409; `outbox` `ServiceRequestStatusChanged`. G5-идемпотентность create-команд и G14 — закрыты.
- S3.3 список/фильтры/пагинация: `GET /api/v1/requests` получил параметр `search` (подстрока по `number` и `description`, без учёта регистра, вместе со `status`, `page`, `pageSize`); API защищены G7a.
- S3.4 audit/outbox: все переходы заявки пишут аудит и `ServiceRequestStatusChanged` в той же транзакции (без изменений).
- S3.5 интеграционные тесты: `ServiceRequestS3IntegrationTests` — формат и последовательность `SR`/`WO` (включая композитный заказ), поиск по номеру/описанию, конкурентная аллокация 8 потоками (уникальные последовательные номера), reject с причиной (409 до triage, 400 на пустую/длинную причину, аудит, outbox, повторный 409).
- Demo-скрипт `scripts/s25-demo-data.py` не менялся.

## 3. Проверки r63

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit (`ServiceFlow.UnitTests`) | **38/38 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **248/248 passed** (r61: 245; +3 S3-теста) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 165 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Frontend build (`tsc --noEmit && vite build`) | успешно; `dist/assets/index-BEyiV_hd.js` 240.58 kB, CSS 3.32 kB (фронтенд в r63 не менялся) |
| `npm test` (`vitest run`) | 3/3 passed |

## 4. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают с baseline).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1; остальные отложенные gates (G1, G2, G4, G8, G9, G10, G11, G12b, G13, G15-S5) не менялись.
- Схема: добавлена только таблица `business_number_sequences` (миграция 14); существующие таблицы не изменялись.
- Git, CI, Production и внешние системы не затрагивались.

## 5. Остаётся

- S4: диагностика/версионные Estimate/EstimateItem (G1/G9), полная матрица пар; S5: Appointment/WorkLog/RepairTask (G8/G15/G16).
- S6: реальный контракт 1С (G4/G6a); S7: полная отмена с `cancel_initiator`/`cancel_reason_code` и синхронизацией статуса SR (G2).
- S8: полная RBAC G7b, уведомления, вложения G10, retention G11/G13.
- S9: PWA и ролевые интерфейсы; S10: G6b/G12b, аналитические витрины, CI; P0–P4.
