# G5 — решение об идемпотентности create-команд (rev 11)

- **Тип:** нормативное решение G5; заменяет rev 10 в указанных ниже пределах
- **Статус:** Proposed, rev 11
- **Предыдущая редакция:** `g5-idempotency-decision-rev10.md` (rev 10); сохранена без изменений
- **Дата:** 2026-12-13
- **Gate:** G5
- **Baseline ER:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Связанная спецификация:** `g5-idempotency-implementation-spec-rev12.md`
- **Границы:** только решение G5. ER baseline, S0, код, SQL, миграции и Git не изменяются

## 0. Что изменено в rev 11

1. Зафиксирован источник домашнего филиала Customer: `customers.branch_id` baseline ER rev5.2 §5.2 и M2 §10.3 CUST-03; отдельная таблица не вводится.
2. Определены источники `ResolvedBranchId` для каждой из трёх команд.
3. Зафиксированы физические имена таблиц доступа: `user_branch_access` и `customer_user_accounts`; `user_branches` и `customer_user_access` не создаются.
4. `lock_timeout = 2s` определён как предел каждой попытки блокировки, а не всей фазы; суммарное ожидание может быть больше.
5. `SET LOCAL lock_timeout = '0'` после проверки филиала — намеренное отключение на остаток транзакции.
6. Различены `55P03` (`lock_not_available`) и `57014` (`query_canceled`).
7. Добавлены проверки 69–72; остальные решения rev 10 сохранены.

## 1. Нормативный статус

Rev 11 заменяет rev 10 в части:

- источника домашнего филиала Customer и `ResolvedBranchId`;
- физических имён таблиц доступа;
- семантики `lock_timeout` и различия `55P03`/`57014`.

Остальные положения rev 10, включая минимальную авторизацию, проверку активности филиала и границу блокировки Customer, сохраняются. При расхождении rev 11 имеет приоритет.

Спецификация rev 12 и критерии rev 12 ссылаются на rev 11 как на нормативный источник.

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
- конкурентный отзыв роли или `user_branch_access` после проверки не отменяет уже выполняющуюся команду;
- более строгая политика отзыва — G7b или отдельное решение;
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

- `user_branch_access`: PK `(user_id, branch_id)`, поля `access_scope`, `granted_at`; ER rev5.2 §4.3/§5.2; отдельная таблица `user_branches` не создаётся (план rev6 §3.3);
- `customer_user_accounts`: UNIQUE `(customer_id, user_id)` и UNIQUE `(contact_id)`; ER rev5.2 §4.1/§5.1; таблица `customer_user_access` не создаётся и не используется;
- G5 обращается к этим именам буквально; конкурирующей схемы авторизации нет;
- Data Dictionary с `user_branches`/`customer_user_access` отстаёт от ER rev5.2; его обновление — отдельное изменение вне G5.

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
- TTL 168 часов, физическое хранение до 192 часов;
- запрет запятой в `Idempotency-Key`;
- `service_requests.branch_id = customers.branch_id` в G5 v1. Сверено с M2 §3.6, §6 и §10.3 CUST-03, а также ER rev5.2 §5.2: M2 и ER определяют `service_requests.branch_id` как исполняющий филиал и не фиксируют его равенство домашнему филиалу Customer; G5 v1 сознательно использует домашний филиал Customer как исполняющий, другой исполняющий филиал не поддерживается и требует отдельного решения.

## 7. Критерии принятия

G5 считается закрытым, когда:

1. приняты решение rev 11, спецификация rev 12, ER-проект rev 12 и план persisted users/branches rev 6;
2. `users`/`branches` persisted и подтверждены отдельно;
3. ER rev5.3 применена после `users`/`branches`;
4. все PostgreSQL-тесты критериев rev 12 проходят;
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
