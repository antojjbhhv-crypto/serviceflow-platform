# G5 — решение об идемпотентности create-команд (rev 12)

- **Тип:** нормативное решение G5; заменяет rev 11 в указанных ниже пределах
- **Статус:** Proposed, rev 12
- **Предыдущая редакция:** `g5-idempotency-decision-rev11.md` (rev 11); сохранена без изменений
- **Дата:** 2026-12-13
- **Gate:** G5
- **Baseline ER:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Связанная спецификация:** `g5-idempotency-implementation-spec-rev13.md`
- **Границы:** только решение G5. ER baseline, S0, код, SQL, миграции и Git не изменяются

## 0. Что изменено в rev 12

1. Семантика отзыва расширена на `customer_user_accounts`: отзыв после проверки не отменяет текущую команду, но следующая команда проверку не проходит.
2. `access_scope` в `user_branch_access`: G5 v1 принимает только `NULL`; непустое значение до G7b даёт `403 branch_access_denied`.
3. Зафиксирована целостность `customer_user_accounts`: составной FK `(customer_id, contact_id) → customer_contacts(customer_id, id)` и обычные FK.
4. При подготовке rev 12 добавлены проверки 73–75; последующие проверки и расширения тестового набора закрепляются в актуальных критериях приёмки.

## 1. Нормативный статус

Rev 12 заменяет rev 11 в части:

- семантики отзыва роли, `user_branch_access` и `customer_user_accounts`;
- условия `access_scope` для `user_branch_access`;
- целостности `customer_user_accounts`.

Остальные положения rev 11, включая источник филиала, физические имена таблиц и семантику `lock_timeout`, сохраняются. При расхождении rev 12 имеет приоритет.

Спецификация rev 13 и критерии rev 13 ссылаются на rev 12 как на нормативный источник.

## 2. Минимальная авторизация

G5 не закрывает G7b. Для трёх разрешённых команд действуют только минимальные правила.

Все команды требуют:

- аутентифицированного пользователя;
- `users.status = 'ACTIVE'`;
- проверку внутри транзакции G5.

| Endpoint | Минимальное правило |
| --- | --- |
| `POST /customers` | роль Administrator или Dispatcher; активный `user_branch_access` для target-филиала |
| `POST /customers/{id}/contacts` | роль Administrator или Dispatcher; активный `user_branch_access` для филиала родительского Customer |
| `POST /service-requests` | Administrator/Dispatcher с доступом к филиалу Customer **или** Customer, связанный с этим Customer через `customer_user_accounts` |

Правила:

- отсутствие роли — `403 role_forbidden`;
- отсутствие доступа к филиалу — `403 branch_access_denied`;
- Customer без связи с целевым Customer — `403 customer_access_denied`;
- проверка выполняется после `FOR SHARE` пользователя/Customer и до `lock_key`;
- авторизация проверяется в начале команды внутри транзакции;
- конкурентный отзыв роли, `user_branch_access` или `customer_user_accounts` после проверки не отменяет уже выполняющуюся команду;
- следующая команда после отзыва проверку не проходит;
- сериализация отзыва и команды не входит в G5; это G7b или отдельное решение;
- G5 не вводит глобальный обход филиалов для Administrator; отсутствие `user_branch_access` даёт `403`.

## 2.1. Источник домашнего филиала Customer

`customers.branch_id` — не новое поле и не отдельная таблица:

- baseline ER rev5.2 §5.2 определяет `customers.branch_id` как домашний/обслуживающий филиал клиента;
- M2 §10.3 CUST-03 требует обязательность `branch_id` и ссылку на существующий филиал;
- физическое отображение — колонка `branch_id` таблицы `customers`, FK → `branches(id)`; обязательность следует из M2 CUST-03;
- ER amendment для этого поля не требуется;
- Data Dictionary, в котором поле отсутствует, отстаёт от baseline; его обновление — отдельное изменение вне G5.

| Команда | Источник `ResolvedBranchId` |
| --- | --- |
| `POST /customers` | `users.branch_id` создателя; значение записывается в новый `customers.branch_id` |
| `POST /customers/{id}/contacts` | `customers.branch_id` родительского Customer |
| `POST /service-requests` | `customers.branch_id` Customer; ограничение G5 v1 |

Во всех случаях строка-источник читается и удерживается `FOR SHARE` до commit или rollback.

## 2.2. Физические имена таблиц доступа

`user_branch_access` и `customer_user_accounts` — физические имена baseline ER rev5.2, а не логические псевдонимы:

- `user_branch_access`: PK `(user_id, branch_id)`, поля `access_scope`, `granted_at`; ER rev5.2 §4.3/§5.2; G5 v1 принимает только строки с `access_scope IS NULL`; непустое значение даёт `403 branch_access_denied` до G7b; отдельная таблица `user_branches` не создаётся (план rev7 §3.3);
- `customer_user_accounts`: UNIQUE `(customer_id, user_id)` и UNIQUE `(contact_id)`; ER rev5.2 §4.1/§5.1; таблица `customer_user_access` не создаётся и не используется;
- G5 обращается к этим именам буквально; конкурирующей схемы авторизации нет;
- Data Dictionary с `user_branches`/`customer_user_access` отстаёт от ER rev5.2; его обновление — отдельное изменение вне G5.

### 2.3. Целостность `customer_user_accounts`

- baseline ER rev5.2 §4.4 задаёт составной FK `(customer_id, contact_id) → customer_contacts(customer_id, id)`; `customer_contacts` имеет UNIQUE `(customer_id, id)`;
- обычные FK: `customer_id → customers(id)`, `user_id → users(id)`; `contact_id` nullable и UNIQUE;
- UNIQUE `(customer_id, user_id)` не допускает две привязки одного пользователя к одному Customer;
- G5 не добавляет проверку принадлежности контакта: её обеспечивает БД;
- запрос авторизации Customer при `POST /service-requests` читает `customer_user_accounts` по `customer_id` и `user_id` и не может принять строку с контактом другого Customer.

## 3. Активность филиала

- После определения `ResolvedBranchId` строка `branches` блокируется `FOR SHARE`.
- Требуется `branches.is_active = true`.
- Неактивный филиал — `409 branch_inactive`.
- Конкурентная деактивация филиала ждёт завершения G5.
- Если деактивация зафиксирована раньше, G5 получает `409 branch_inactive`.
- Проверка активности выполняется до `lock_key` и до бизнес-команды.
- При ошибке не создаются ни бизнес-запись, ни запись идемпотентности.

Порядок блокировок: `users` → `Customer` (если нужен) → `branches` → `lock_key` → advisory.

## 4. Ожидание pre-advisory FOR SHARE

`pg_try_advisory_xact_lock` не ждёт. Но `FOR SHARE` пользователя, Customer и филиала может ждать конкурентную транзакцию.

Политика:

- `lock_timeout = 2s` — предел каждой отдельной попытки получения блокировки, не всей фазы и не общий deadline;
- три последовательные попытки (`users`, Customer, `branches`) могут суммарно ждать до ~6 секунд, каждая ограничена 2 секундами;
- перед попытками выполняется `SET LOCAL lock_timeout = '2s'`; после проверки филиала — `SET LOCAL lock_timeout = '0'`, это намеренное отключение на остаток текущей транзакции;
- после commit или rollback действует прежняя сессионная настройка; G5 не восстанавливает её внутри транзакции;
- `55P03` (`lock_not_available`) на попытке pre-advisory блокировки — `503 concurrent_update` с `Retry-After: 1`;
- это не `idempotency_key_busy`; advisory-блокировка ещё не проверялась;
- `57014` (`query_canceled`, в том числе `statement_timeout` или отмена клиентом) — общая ошибка, не `concurrent_update` и не `idempotency_key_busy`;
- `55P03` вне pre-advisory фазы не ожидается и трактуется как общая ошибка;
- бизнес-запись и запись идемпотентности не создаются;
- для `pg_try_advisory_xact_lock` `lock_timeout` не используется;
- `503 idempotency_key_busy` остаётся только для `false` от try-lock.

## 5. Граница блокировки Customer

`FOR SHARE` на Customer в G5:

- защищает чтение `customers.branch_id` и стабильность филиала;
- не захватывает Asset, ServiceRequest или WorkOrder;
- не задаёт общую иерархию блокировок Customer/Asset;
- не заменяет Gate R1 и правила RegisterAsset.

## 6. Сохранение остальных решений rev 9

Без изменений действуют:

- `pg_try_advisory_xact_lock` как основная сериализация;
- частичные уникальные индексы как окончательная защита;
- завершённые записи без `state`;
- `response_status` 200..299;
- `POST /assets` заблокирован Gate R1;
- baseline ER rev5.2;
- `ITransactionRunner` владеет транзакцией;
- TTL 168 часов; удаление физической строки не позднее 192 часов — операционная цель фоновой очистки, а не безусловная гарантия; при задержке строка может храниться дольше, но replay после 168 часов недоступен;
- запрет запятой в `Idempotency-Key`;
- `service_requests.branch_id = customers.branch_id` в G5 v1. Сверено с M2 §3.6, §6 и §10.3 CUST-03, а также ER rev5.2 §5.2: M2 и ER определяют `service_requests.branch_id` как исполняющий филиал и не фиксируют его равенство домашнему филиалу Customer; G5 v1 сознательно использует домашний филиал Customer как исполняющий, другой исполняющий филиал не поддерживается и требует отдельного решения.

## 7. Критерии принятия

G5 считается закрытым, когда:

1. приняты решение rev 12, спецификация rev 13, ER-проект rev 13 и план persisted users/branches rev 7;
2. `users`/`branches` persisted и подтверждены отдельно;
3. ER rev5.3 применена после `users`/`branches`;
4. все PostgreSQL-тесты критериев rev 13 проходят;
5. `POST /categories` и `POST /models` требуют ключ и не создают дублей;
6. конкурентный запрос с тем же ключом получает `503`, а `409` возникает только после commit первого запроса;
7. `POST /assets`/`RegisterAsset` остаются заблокированы Gate R1;
8. S0/Roadmap обновлены отдельным разрешённым изменением;
9. S2/S3 разблокированы только явным решением владельца.

## 8. Что не входит

- `POST /assets` до Gate R1;
- `PATCH`, GET, login;
- 1С `request_id`/`payload_hash`;
- замена G1;
- код, SQL, миграции, ER baseline, S0 и Git;
- обновление Data Dictionary и ER baseline для `customers.branch_id`;
- полная RBAC G7b;
- общая иерархия блокировок Customer/Asset.
