# ServiceFlow r64 — S3 closure/reopen/contact and migration 15

- **Ревизия:** r64 (review candidate), 2026-12-17
- **База:** r63 (`A:\serviceflow-platform-v0.1-r63-2026-12-17.zip`)
- **Основание:** продолжение S3 по указанию владельца; G14 уже принят в r63 документированным решением `docs/m3/decisions/g14-business-number-format-rev1.md`.
- **Статус:** кандидат на ревью; **не v1.0.0**; остальные отложенные gates не менялись.

## 1. Что добавлено в r64

### 1.1. `service_requests.customer_contact_id` (S3)

- Колонка nullable + составной FK `service_requests (customer_id, customer_contact_id) → customer_contacts (customer_id, id)` `ON DELETE RESTRICT` + индекс (миграция 15).
- `CreateServiceRequestRequest.CustomerContactId` (optional): контакт должен существовать у этого же клиента (404), быть активным (409); проверка выполняется в транзакции создания.
- `ServiceRequestDto` получил `customerContactId`, `closedAt`, `closedReason`, `reopenedReason`.

### 1.2. Закрытие и повторное открытие заявки (ER §6.1, M2 §11.4)

- Домен: `ServiceRequest.Close(reason)` (`Resolved → Closed`, обязательная причина 1–1000, `closed_at`/`closed_reason`), `ServiceRequest.Reopen(reason)` (`Closed → Triaged`, причина обязательна, `closed_at`/`closed_reason` очищаются, `reopened_reason` сохраняется; номер не меняется).
- API: `POST /api/v1/requests/{id}/close` и `POST /api/v1/requests/{id}/reopen` требуют тело `{ "reason": "..." }`; 400 на пустую/длинную причину; 409 на недопустимый статус; аудит `request.closed` / `request.reopened` с причиной; outbox `ServiceRequestStatusChanged`. Роли: Administrator, Dispatcher.
- `audit_logs` сохраняет прежнее закрытие после reopen.

### 1.3. Миграция 15

- `20261217133719_S32ServiceRequestContactReasons`: добавляет `closed_reason` (`text NOT NULL DEFAULT ''`), `customer_contact_id` (nullable), `reopened_reason` (`text NOT NULL DEFAULT ''`), индексы и FK.
- `PostgreSqlMigrationTests` обновлён: 15 миграций; проверка колонок `customer_contact_id` (nullable), `closed_reason`/`reopened_reason` (NOT NULL).

### 1.4. Тесты

- `ServiceRequestS3IntegrationTests` расширен до 5 тестов: (1) G14 формат/последовательность/поиск; (2) конкурентная аллокация; (3) reject с причиной; (4) close/reopen с причинами и неизменностью номера; (5) создание заявки с контактом (чужой/неизвестный/неактивный/активный).
- Unit: `OperationsLifecycleTests` обновлён под `Close(reason)`.

## 2. Проверки r64

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit (`ServiceFlow.UnitTests`) | **38/38 passed** |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **250/250 passed** (r63: 248; +2 S3-теста) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 167 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` | 0 |
| Frontend build / Vitest | без изменений фронтенда; ранее 240.58 kB / 3/3 |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают).
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1; остальные отложенные gates не менялись.
- Миграций: 15 (новая — S32); предыдущие таблицы не менялись, кроме добавленных колонок `service_requests`.
- Git, CI, Production и внешние системы не затрагивались.

## 4. Остаётся

- S3: синхронизация статусов SR по M2 §11.4 (waiting customer/parts, return to triage, close before/after start, resolve/close through work order lifecycle).
- S4: версионные Estimate/EstimateItem (G1/G9), диагностика; S5: Appointment/WorkLog/RepairTask (G8/G15/G16).
- S6: контракт 1С (G4/G6a); S7: полная отмена с `cancel_initiator`/`cancel_reason_code` (G2).
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
