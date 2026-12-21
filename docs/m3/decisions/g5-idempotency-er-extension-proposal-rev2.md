# G5 — проект ER-расширения: client_idempotency_records (rev 2)

- **Тип:** проект ER-ревизии; не является принятой ER-ревизией
- **Статус:** Proposed, rev 2; ER rev5.2 не изменяется
- **Предыдущая редакция:** `g5-idempotency-er-extension-proposal.md` (rev 1); сохранена без изменений
- **Дата:** 2026-12-12
- **Gate:** G5
- **Основание:** `g5-idempotency-decision-rev4.md`, 46 492 байта, SHA256 `7982E0CFA0D7AF03A39FD8016D3CB51CA7F6861BE819701B450AA8C90051D2D5`
- **Baseline ER:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Предлагаемая ревизия:** ER rev5.3
- **Границы:** только проект ER-расширения. `docs/er-diagram.md`, код, миграции, SQL, S0, M2, ADR, Roadmap и Git не изменяются

## 1. Назначение

ER rev5.3 добавляет таблицу `client_idempotency_records` для хранения ключей create-команд, fingerprint запроса и результата выполнения в той же транзакции, что и бизнес-изменение.

Таблица не заменяет:

- `integration_outbox.idempotency_key`;
- `part_reservation_requests.request_id` + `payload_hash`;
- `eventId`/Inbox.

## 2. Предпосылки применения

Таблица ссылается на `users` и `branches`. В текущей реализации:

- `users` обслуживается `InMemoryUserStore`, таблицы `users` в БД нет;
- `branches` в БД также отсутствует;
- ER rev5.2 содержит эти сущности, но миграции для них ещё не созданы.

Поэтому ER rev5.3 нельзя применять до появления реальных таблиц `users` и `branches`. Нельзя заменять FK на «временные» UUID без ссылочной целостности: это нарушит G5 и ER.

## 3. Таблица

`client_idempotency_records`:

| Поле | Тип | Ограничения | Назначение |
| --- | --- | --- | --- |
| `id` | `uuid` | PK | Идентификатор записи |
| `user_id` | `uuid` | `NOT NULL`, FK `users(id)` `ON DELETE RESTRICT` | Владелец ключа |
| `scope_kind` | `text` | `NOT NULL`, CHECK `BRANCH`/`GLOBAL` | Класс scope |
| `branch_id` | `uuid` | NULL, FK `branches(id)` `ON DELETE RESTRICT` | Target-филиал для `BRANCH`; NULL для `GLOBAL` |
| `method` | `text` | `NOT NULL`, CHECK `POST` в v1 | HTTP-метод |
| `endpoint` | `text` | `NOT NULL`, CHECK 1..2048 | Канонический путь без query |
| `key_hash` | `bytea` | `NOT NULL`, length 32 | SHA-256 ключа |
| `fingerprint` | `bytea` | `NOT NULL`, length 32 | SHA-256 канонизированного запроса |
| `state` | `text` | `NOT NULL`, CHECK `COMPLETED` | Видимый `IN_PROGRESS` не вводится |
| `response_status` | `integer` | `NOT NULL`, CHECK 100..599 | Первоначальный HTTP-статус |
| `response_body` | `bytea` | `NOT NULL`, `octet_length <= 65536` | Исходные байты тела |
| `response_headers` | `jsonb` | `NOT NULL`, CHECK JSON-массив | Упорядоченный массив `{name,value}` |
| `resource_type` | `text` | NULL | Например, `equipment_category` |
| `resource_id` | `uuid` | NULL | Созданный ресурс |
| `created_at` | `timestamptz` | `NOT NULL`, default `clock_timestamp()` | UTC |
| `expires_at` | `timestamptz` | `NOT NULL`, CHECK `created_at + interval '168 hours'` | Срок хранения 168 часов |

`response_headers` хранится массивом, а не объектом, чтобы сохранять порядок и повторяющиеся заголовки. Разрешённые заголовки — `Location`, `Content-Type`, `ETag`; запрещены `Set-Cookie`, `Date`, `Server`, `Connection`, `Content-Length`, `Transfer-Encoding` и значения с CR/LF.

## 4. Ограничения

Обязательные CHECK:

- `scope_kind IN ('BRANCH','GLOBAL')`;
- `(scope_kind='BRANCH' AND branch_id IS NOT NULL) OR (scope_kind='GLOBAL' AND branch_id IS NULL)`;
- `state = 'COMPLETED'`;
- `method = 'POST'` для v1;
- `octet_length(key_hash) = 32`;
- `octet_length(fingerprint) = 32`;
- `octet_length(response_body) <= 65536`;
- `response_status BETWEEN 100 AND 599`;
- `jsonb_typeof(response_headers) = 'array'`;
- `length(endpoint) BETWEEN 1 AND 2048`;
- `expires_at = created_at + interval '168 hours'`;
- `(resource_type IS NULL) = (resource_id IS NULL)`.

`resource_type`/`resource_id` либо оба NULL, либо оба заполнены; согласованность с телом ответа проверяется приложением.

`created_at` и `expires_at` вычисляются от одного значения `clock_timestamp()` в одной вставке. Два отдельных вызова недопустимы: CHECK `expires_at = created_at + interval '168 hours'` иначе не пройдёт. Генерируемая колонка не используется.

## 5. Уникальность и индексы

Частичные уникальные индексы:

- `BRANCH`: `(user_id, branch_id, method, endpoint, key_hash) WHERE scope_kind='BRANCH'`;
- `GLOBAL`: `(user_id, method, endpoint, key_hash) WHERE scope_kind='GLOBAL'`.

Индекс:

- `(expires_at)` — очистка истёкших записей.

Не вводится:

- общий уникальный индекс без scope-предиката;
- уникальность по `fingerprint`;
- индекс по `response_body`/`response_headers`.

## 6. Ссылочная целостность и retention

- `user_id` → `users.id`, `ON DELETE RESTRICT`;
- `branch_id` → `branches.id`, `ON DELETE RESTRICT`;
- каскадное удаление бизнес-данных запрещено;
- очистка удаляет только записи с `expires_at <= clock_timestamp()`;
- `response_body` хранится не дольше срока хранения;
- очистка не удаляет `audit_logs`, outbox/inbox и бизнес-сущности.

## 7. Миграция

Порядок:

1. `users` и `branches` уже существуют в БД.
2. Создать `client_idempotency_records`.
3. Создать два частичных уникальных индекса и индекс `expires_at`.
4. Проверить CHECK-ограничения и FK.
5. Не изменять бизнес-таблицы.

`Down` удаляет только `client_idempotency_records` и её индексы; бизнес-данные не затрагиваются. Применение и откат — только на одноразовой БД; автоматический откат на реальных данных не выполняется.

## 8. Проверки ER rev5.3

- Таблица и все колонки существуют с указанными типами.
- CHECK scope/branch/state/method/length/expires_at работают.
- FK `users`/`branches` имеют `RESTRICT`.
- Оба частичных уникальных индекса существуют с точными предикатами.
- Индекс `expires_at` существует.
- `response_headers` принимает только JSON-массив.
- Вставка `response_body` > 64 KiB отклоняется.
- `expires_at` не может отличаться от `created_at + 168 hours`.
- Каскадное удаление бизнес-данных отсутствует.

## 9. Решения по ранее открытым вопросам

1. `resource_type` и `resource_id` — оба NULL или оба заполнены; CHECK добавлен.
2. Отдельный индекс для диагностики replay не вводится без подтверждённого запроса.
3. `endpoint` ограничен 2048 символами.
4. `response_headers` — упорядоченный массив `{name,value}`; допустимый список и защита от CR/LF проверяются приложением.
5. Технический audit replay не вводится до отдельного решения G11.

## 10. Что не входит

- Изменение бизнес-таблиц.
- Реализация G5, middleware, canonicalizer, cleanup job.
- `POST /assets`/Gate R1.
- Статусные команды.
- SQL, EF-миграции, код, Git.
