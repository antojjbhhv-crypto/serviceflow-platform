# G4 / G6a — HTTP-контракт ServiceFlow ↔ 1С:Предприятие 8.3 (проект rev 1)

- **Дата:** 2026-12-17
- **Gate:** G4 (внешний HTTP-контракт 1С, D-10, D-12) и G6a (контракт Outbox/Inbox и доставка событий)
- **Статус:** **Proposed — не принято.** Требуется подтверждение владельца и разработчика 1С. До принятия S6/S7 остаются заблокированными (решение владельца 2026-12-17: продолжать блок C только после реального контракта 1С; mock не закрывает G4).
- **Основание:** ТЗ ServiceFlow §7 (задачи интеграции, HTTP/JSON, надёжность, разделение ответственности); `onec-mock/app.py` (текущий mock-контракт); M2 §11.8 (сценарии D/E), roadmap rev 0.4 (G2, G4, G6a, S6.1–S6.7); S0 Decision Register r2 (G4, G6a).
- **Граница:** документ — предложение контракта для согласования с 1С. Код, миграции и mock по этому документу не изменяются до его принятия; существующий mock остаётся тестовым.

## 1. Общая часть

| Параметр | Предложение |
| --- | --- |
| Транспорт | HTTP/1.1, JSON UTF-8 (`Content-Type: application/json`), базовый URL из конфигурации (`Integrations:OneC:BaseUrl`), только сервер-сервер (браузер к 1С не обращается) |
| Аутентификация | заголовок `X-ServiceFlow-Token` (общий секрет из секрет-хранилища; в Git не хранится); альтернатива Basic Auth — по решению 1С |
| Версионирование | префикс `/api/v1`; несовместимое изменение — `/api/v2` |
| Тайм-аут запроса ServiceFlow → 1С | 10 с (настраиваемый), повтор — не более 3 попыток с экспоненциальной задержкой; тайм-аут не означает отказ от запроса |
| Идемпотентность | `requestId` (строка, уникальный идентификатор запроса от ServiceFlow, формат `sf-<workOrderId>-<attemptScope>-<n>`); повтор с тем же `requestId` и тем же `payloadHash` возвращает прежний результат, не создавая второе резервирование; тот же `requestId` с другим `payloadHash` → `409 request_conflict` |
| Идемпотентность освобождения | повторный `release` уже освобождённого резерва → `200 {status: "released"}`; неизвестный `reservationId` → `404`/`status: not_found` |
| Владение данными | ServiceFlow — заказы, потребность; 1С — номенклатура, цены, склады, остатки, фактические резервы/документы. Прямой доступ к БД 1С запрещён |
| D-10 | внешние идентификаторы: `externalId` (строка, GUID 1С или код по решению 1С) в ответах номенклатуры, складов, резервов; хранятся отдельными nullable-полями с уникальным индексом |
| D-12 | точность количеств: `quantity numeric(18,4)` > 0; ответ 1С возвращает `reserved` с той же точностью; единицы измерения — из номенклатуры 1С |
| Ошибки | `{ "code": "string", "message": "string", "retryable": true|false }`; коды `validation_error`, `not_found`, `request_conflict`, `insufficient_stock`, `internal_error`, `temporarily_unavailable` |

## 2. Эндпоинты (предложение)

### 2.1. `POST /api/v1/reservations` — резервирование

Запрос:

```json
{
  "requestId": "sf-wo-1042-1",
  "payloadHash": "sha256:<hex>",
  "workOrderId": "…",
  "warehouseId": "warehouse-01",
  "items": [
    { "sku": "SSD-001", "quantity": 1 },
    { "sku": "RAM-016", "quantity": 2 }
  ]
}
```

Ответ `200`:

```json
{
  "requestId": "sf-wo-1042-1",
  "status": "reserved",
  "reservationId": "1c-res-5831",
  "items": [
    { "sku": "SSD-001", "requested": 1, "reserved": 1 },
    { "sku": "RAM-016", "requested": 2, "reserved": 2 }
  ],
  "error": null
}
```

Статусы ответа: `reserved` (все позиции зарезервированы), `partial` (часть позиций зарезервирована — `items[].reserved` меньше `requested`; резервируется ровно то, что в `items[].reserved`), `failed` (ничего не зарезервировано; `error` заполнен), `timeout` (1С не успела дать ответ за отведённое время — ServiceFlow повторяет с тем же `requestId`; до сверки резерв не считается подтверждённым и не списывается). HTTP-коды: `200` для всех трёх статусов результата, `400` — невалидный запрос, `409` — конфликт `requestId`/`payloadHash`, `503` — временная недоступность (`retryable=true`).

### 2.2. `GET /api/v1/reservations/{reservationId}` — сверка (reconciliation)

Используется для `ReconcilePartReservation` после `TIMEOUT`/неопределённого исхода. Ответ: `{ "reservationId", "requestId", "status": "reserved|partial|released|cancelled|not_found", "items": [{ "sku", "reserved" }] }`.

### 2.3. `POST /api/v1/reservations/{reservationId}/release` — освобождение

Тело опционально: `{ "requestId": "sf-…", "reason": "work_order_cancelled" }`. Ответ: `{ "reservationId", "status": "released" }` (идемпотентно). Если 1С не может освободить сразу — `202` с `status: "releasing"` и последующей сверкой через §2.2 (без выдумывания дополнительных статусов в ServiceFlow: резерв остаётся `pending_release` до подтверждения).

### 2.4. `GET /api/v1/nomenclature?modifiedSince=<iso8601>&page=<n>&pageSize=<m>` — каталог

Ответ: `{ "items": [{ "externalId", "sku", "name", "unit", "unitPrice", "currency", "isActive", "modifiedAt" }], "nextPage": null|n, "total": n }`. ServiceFlow хранит локальный снимок (`parts`) как неавторитетный; источник истины — 1С.

### 2.5. `GET /api/v1/stocks?warehouseId=<id>` — снимок остатков

Ответ: `{ "capturedAt": "iso8601", "warehouseId", "items": [{ "sku", "available": "0.0000" }] }`; снимок помечается временем захвата и не считается бухгалтерской истиной.

### 2.6. `POST /api/v1/events` (G6a) — события ServiceFlow для 1С

Конверт: `{ "eventId": "uuid", "eventType": "string", "eventVersion": 1, "occurredAt": "iso8601", "aggregateType": "WorkOrder|PartReservation|ServiceRequest", "aggregateId": "uuid", "correlationId": "uuid", "causationId": "uuid|null", "payload": { … } }`. Доставка at-least-once из `integration_outbox`; получатель дедуплицирует по `eventId`; ответ `200/202` — принято, `4xx` — не повторять без изменения, `5xx`/тайм-аут — повтор с backoff, после лимита попыток — в очередь ручного разбора.

## 3. Что нужно от владельца и 1С для принятия G4 (открытые вопросы)

1. Есть ли в вашей конфигурации 1С:Предприятие 8.3 HTTP-сервисы (расширение/обработка) и можно ли их доработать под §2? Пришлите описание существующих HTTP-сервисов, если они есть.
2. Формат идентификаторов: GUID 1С (`externalId`), артикул (`sku`) или оба; как кодируется `warehouseId`.
3. Аутентификация: общий секрет-заголовок, Basic или что-то иное.
4. Поддерживается ли частичное резервирование (`partial`) или 1С резервирует всё-или-ничего.
5. Есть ли в 1С механизм отложенного подтверждения (callback/очередь) или достаточно сверки `GET /reservations/{id}`.
6. Как передаются номенклатура и остатки: pull (`GET /nomenclature`, `GET /stocks`) или push из 1С.
7. Единицы измерения и точность количеств (D-12): подтвердить `numeric(18,4)` и правила округления при резервировании.
8. Подтвердить конверт событий §2.6 и коды ошибок §1.

## 4. Влияние на S6/S7 после принятия

- S6.1: каталог и снимки остатков (`parts` + `part_stock_snapshots`/эквивалент по ER).
- S6.2: `PartReservation` со статусами `NEW/SENDING/RESERVED/PARTIAL/FAILED/TIMEOUT/PENDING_RELEASE/RELEASE_FAILED/RELEASED/CANCELLED` — уточнить перечень по ER §6.5 после G4 (частичный резерв и `TIMEOUT` требуют ER-уточнения).
- S6.3–S6.4: outbox/inbox, отправитель с lease, повтор без дубля, `request_id` + `payload_hash`.
- S6.5–S6.6: `ReconcilePartReservation`, поздний резерв и отмена (сценарии уже частично реализованы на mock в r66–r68 и остаются в силе).
- S7.3: компенсация резервов при отмене — durable-часть через 1С по §2.3.

## 5. Статус gates

- G4: **Proposed (rev 1), не принято** — S6 заблокирован.
- G6a: **Proposed (rev 1), не принято** — S6/S7 заблокированы.
- Код и mock в r80 не изменялись; при принятии контракта — миграции, адаптер, mock и интеграционные тесты отдельным инкрементом.
