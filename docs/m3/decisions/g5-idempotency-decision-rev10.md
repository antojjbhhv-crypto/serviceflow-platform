# G5 — решение об идемпотентности create-команд (rev 10)

- **Тип:** нормативное решение G5; заменяет rev 9 в указанных ниже пределах
- **Статус:** Proposed, rev 10
- **Предыдущая редакция:** `g5-idempotency-decision-rev9.md` (rev 9); сохранена без изменений
- **Дата:** 2026-12-13
- **Gate:** G5
- **Baseline ER:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Связанная спецификация:** `g5-idempotency-implementation-spec-rev11.md`
- **Границы:** только решение G5. ER baseline, S0, код, SQL, миграции и Git не изменяются

## 0. Что изменено в rev 10

1. Зафиксированы минимальные правила авторизации для трёх разрешённых create-команд.
2. Добавлена проверка `branches.is_active` с блокировкой строки филиала `FOR SHARE`.
3. Определена политика ожидания pre-advisory `FOR SHARE`: 2 секунды, `503 concurrent_update`, не `idempotency_key_busy`.
4. Уточнено, что блокировка Customer в G5 защищает только чтение филиала и не задаёт иерархию R1.
5. Уточнены тесты 64 и 65; добавлены проверки неактивного филиала и тайм-аута строковой блокировки.
6. Остальные решения rev 9 сохранены.

## 1. Нормативный статус

Rev 10 заменяет rev 9 в части:

- минимальной авторизации для BRANCH-команд;
- проверки активности филиала;
- политики ожидания pre-advisory `FOR SHARE`;
- границы блокировки Customer.

Все остальные положения rev 9 сохраняются. При расхождении rev 10 имеет приоритет.

Спецификация rev 11 и критерии rev 11 ссылаются на rev 10 как на нормативный источник.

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

- на фазу pre-advisory row locks устанавливается `lock_timeout = 2s`;
- после фазы `lock_timeout` сбрасывается;
- `55P03` на этой фазе — `503 concurrent_update` с `Retry-After: 1`;
- это не `idempotency_key_busy`; advisory-блокировка ещё не проверялась;
- бизнес-запись и запись идемпотентности не создаются;
- `57014` и отмена клиентом обрабатываются общим контрактом;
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
- `service_requests.branch_id = customers.branch_id` в G5 v1. Сверено с M2 §3.6 и §6: M2 определяет `branch_id` как исполняющий филиал и не фиксирует его равенство домашнему филиалу Customer; G5 v1 сознательно использует домашний филиал Customer как исполняющий, другой исполняющий филиал не поддерживается и требует отдельного решения.

## 7. Критерии принятия

G5 считается закрытым, когда:

1. приняты решение rev 10, спецификация rev 11, ER-проект rev 11 и план persisted users/branches rev 6;
2. `users`/`branches` persisted и подтверждены отдельно;
3. ER rev5.3 применена после `users`/`branches`;
4. все PostgreSQL-тесты критериев rev 11 проходят;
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
- полная RBAC G7b;
- общая иерархия блокировок Customer/Asset.
