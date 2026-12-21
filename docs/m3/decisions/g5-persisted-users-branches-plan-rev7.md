# G5 — предпосылка: persisted users и branches (rev 7)

- **Тип:** проект отдельной инфраструктурной работы; не является реализацией
- **Статус:** Proposed, rev 7; требуется отдельное разрешение
- **Предыдущая редакция:** `g5-persisted-users-branches-plan-rev6.md` (rev 6); сохранена без изменений
- **Дата:** 2026-12-13
- **Связь:** G5, ER rev5.3, ASP.NET Core Identity
- **Baseline ER:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Границы:** только план. Код, миграции, SQL, ER, S0, G7b и Git не изменяются

## 0. Что изменено в rev 7

1. `access_scope`: G5 v1 принимает только строки с `access_scope IS NULL`; непустые значения до G7b дают `403 branch_access_denied`.
2. Зафиксировано, что отзыв `customer_user_accounts` после проверки не отменяет текущую команду; следующая команда проверку не проходит.
3. Порядок G5 исправлен: блокировка и проверка пользователя выполняются до advisory-блокировки.
4. Для основного филиала создаётся строка `user_branch_access` с `access_scope IS NULL`; seed её создаёт.
5. `users.branch_id` nullable для Customer-пользователя; G5 требует его только для `POST /customers`.
6. Инвариант: `users.branch_id = Y` требует `user_branch_access(user_id, Y)` с `access_scope IS NULL`; смена филиала создаёт или проверяет строку в той же транзакции.
7. Основной доступ защищён: строку текущего основного филиала нельзя удалить или сделать непустой; отзыв — только атомарное переназначение филиала; правило обязательно для всех путей записи.
8. Остальные решения rev 6 сохранены: единый контекст, точное сопоставление ролей, `ConcurrencyStamp`, `ACTIVE`, проверка статуса в транзакции.

## 1. Зачем это нужно

ER rev5.3 добавляет `client_idempotency_records` с FK:

- `user_id → users.id`;
- `branch_id → branches.id`.

В текущей реализации:

- Identity использует `InMemoryUserStore`;
- таблицы `users` в БД нет;
- таблицы `branches` в БД нет;
- `user_branch_access` также отсутствует.

Без persisted `users`/`branches` нельзя создать FK G5-таблицы и нельзя гарантировать, что `user_id` в ключе идемпотентности совпадает с аутентифицированным пользователем.

## 2. Границы

Входит:

- persisted `users`, `roles`, `user_roles`, claims/logins/tokens в объёме, нужном Identity;
- `branches`;
- `user_branch_access` — в минимальном объёме для target-филиала;
- одна таблица пользователей как источник истины;
- миграции и тесты.

Не входит:

- полная RBAC G7b;
- политики выбора филиала;
- UI управления пользователями;
- G5-таблица и G5-код;
- изменение ER rev5.2/5.3;
- Git.

## 3. Фактическое соответствие ER rev5.2

### 3.1. `users`

ER rev5.2 определяет `users` как `IdentityUser<Guid>` со следующими полями:

| Поле ER | Свойство `ServiceFlowUser` | Назначение |
| --- | --- | --- |
| `id` | `Id` | PK, `Guid` |
| `branch_id` | `BranchId` | Основной филиал, FK `branches(id)`; nullable для Customer-пользователя |
| `email` | `Email` | Email |
| `normalized_email` | `NormalizedEmail` | Нормализованный email, UK |
| `user_name` | `UserName` | Логин, UK |
| `normalized_user_name` | `NormalizedUserName` | Нормализованный логин, UK |
| `phone_number` | `PhoneNumber` | Телефон |
| `password_hash` | `PasswordHash` | Хеш пароля |
| `email_confirmed` | `EmailConfirmed` | Подтверждение email |
| `phone_number_confirmed` | `PhoneNumberConfirmed` | Подтверждение телефона |
| `two_factor_enabled` | `TwoFactorEnabled` | Двухфакторный вход |
| `lockout_enabled` | `LockoutEnabled` | Блокировка |
| `lockout_end_utc` | `LockoutEnd` | Конец блокировки, UTC; имя колонки задаётся явно |
| `access_failed_count` | `AccessFailedCount` | Неудачные попытки |
| `security_stamp` | `SecurityStamp` | Штамп безопасности Identity |
| `concurrency_stamp` | `ConcurrencyStamp` | Штамп параллелизма |
| `full_name` | `DisplayName` | Полное имя; существующее свойство `DisplayName` маппится на `full_name` |
| `status` | `Status` | Статус учётной записи |
| `created_at` | `CreatedAt` | Создание, UTC |
| `updated_at` | `UpdatedAt` | Изменение, UTC |

Все стандартные поля `IdentityUser<Guid>` уже присутствуют в ER rev5.2. Дополнительные поля `branch_id`, `full_name`, `status`, `created_at`, `updated_at` также уже описаны. Отдельное ER-изменение для базового Identity Store не требуется.

В ER rev5.2 нет поля `users.is_active`; статус учётной записи хранится в `users.status`. Полей `email_normalized` и `timezone` также нет: используются `email`/`normalized_email` и `branches.display_timezone`.

`users.branch_id` nullable: ER rev5.2 не задаёт для него `NOT NULL` (в диаграмме — `uuid branch_id FK`, отдельного ограничения нет), M2 также не требует обязательности для пользователя. G5 требует его только для `POST /customers`; Customer-пользователь может не иметь филиала и авторизуется через `customer_user_accounts`. Для Contact и ServiceRequest филиал берётся из Customer, а не из `users.branch_id`.

### 3.2. `branches`

| Поле ER | Свойство | Назначение |
| --- | --- | --- |
| `id` | `Id` | PK, `Guid` |
| `code` | `Code` | Код филиала, UK |
| `name` | `Name` | Название |
| `display_timezone` | `DisplayTimezone` | Часовой пояс отображения и SLA |
| `is_active` | `IsActive` | Активность |
| `created_at` | `CreatedAt` | Создание, UTC |

`branches.display_timezone` — фактическое имя поля ER; отдельное поле `timezone` не вводится.

### 3.3. `user_branch_access`

| Поле ER | Свойство | Назначение |
| --- | --- | --- |
| `user_id` | `UserId` | PK, FK `users(id)` |
| `branch_id` | `BranchId` | PK, FK `branches(id)` |
| `access_scope` | `AccessScope` | Область доступа |
| `granted_at` | `GrantedAt` | Дата выдачи, UTC |

Составной PK `(user_id, branch_id)`. Таблица `user_branch_access` уже описана в ER rev5.2; отдельная таблица `user_branches` не создаётся.

`users.branch_id` — основной филиал сотрудника; доступ к дополнительным филиалам — только через `user_branch_access`. Допустимые значения `access_scope` фиксируются в G7b. G5 v1 не интерпретирует непустые значения: принимаются только строки с `access_scope IS NULL`; любое непустое значение до G7b даёт `403 branch_access_denied`.

Для основного филиала (`users.branch_id`) создаётся строка `user_branch_access` с `access_scope IS NULL`. G5 не делает исключения для основного филиала: `POST /customers` требует такую строку, а seed и создание пользователя обязаны её создавать. Customer-пользователь без `users.branch_id` строки не получает и авторизуется через `customer_user_accounts`.

Инвариант: если `users.branch_id = Y`, существует строка `user_branch_access(user_id, Y)` с `access_scope IS NULL`. При изменении основного филиала с X на Y строка Y создаётся или проверяется в той же транзакции; без неё изменение отклоняется. Правило действует для seed, создания пользователя и будущей команды смены филиала.

Первоначальное назначение основного филиала:

- создание нового сотрудника: в одной транзакции `INSERT users(branch_id = Y)` и `INSERT user_branch_access(user_id, Y)` с `access_scope IS NULL`; commit только после успешного создания обеих записей;
- первое назначение существующему пользователю с `users.branch_id IS NULL`: `users FOR UPDATE`, `INSERT user_branch_access(user_id, Y)` с `NULL`, `UPDATE users.branch_id = Y`, commit;
- для обычного переназначения X→Y целевая строка Y должна существовать заранее.

### 3.3.1. Защита доступа к основному филиалу

- Строку `user_branch_access(user_id, Y)`, где Y = `users.branch_id`, запрещено удалять и запрещено менять на непустой `access_scope`, пока `users.branch_id = Y`.
- Отзыв основного филиала выполняется только атомарным переназначением в одной транзакции: `users.branch_id = Z`, строка `user_branch_access(user_id, Z)` с `access_scope IS NULL`, удаление строки Y.
- Обычное изменение доступа — вставка, изменение или удаление строки `user_branch_access` без изменения `users.branch_id`: любой путь записи (HTTP, фоновая задача, административная операция, seed, maintenance) сначала читает пользователя `FOR SHARE`, проверяет `users.branch_id` и то, что изменяемый филиал не основной, затем меняет строку доступа. `FOR SHARE` совместим с `FOR SHARE` G5, поэтому отзыв дополнительного доступа проходит параллельно; при этом он блокирует `UPDATE` пользователя, необходимый для переназначения.
- Атомарное переназначение основного филиала — отдельная операция: `users FOR UPDATE`, проверка нового филиала и строки `user_branch_access(user_id, Z)` с `access_scope IS NULL`, изменение `users.branch_id`, удаление старой строки Y, одна транзакция.
- Прямой `UPDATE`/`DELETE` `user_branch_access` без одного из этих двух протоколов запрещён для всех путей записи.
- Инвариант обеспечивается прикладными протоколами, а не ограничением БД: обычные FK не требуют наличия строки `user_branch_access` для `users.branch_id`. Привилегированное прямое SQL-изменение может его обойти; модель доступа к БД должна ограничивать запись в `users` и `user_branch_access`.
- Отзыв доступа к дополнительному филиалу (не равному `users.branch_id`) — отдельная операция; он не отменяет уже проверенную G5-команду.

### 3.4. Identity-таблицы и роль

ER rev5.2 уже содержит:

- `roles` — `IdentityRole<Guid>` с `code`, `name`, `normalized_name`, `concurrency_stamp`;
- `user_roles` — `IdentityUserRole<Guid>`;
- `user_claims` — `IdentityUserClaim<Guid>`;
- `role_claims` — `IdentityRoleClaim<Guid>`;
- `user_logins` — `IdentityUserLogin<Guid>`;
- `user_tokens` — `IdentityUserToken<Guid>`.

Точное сопоставление `ServiceFlowRole : IdentityRole<Guid>`:

| Свойство | Колонка ER | Правило |
| --- | --- | --- |
| `Id` | `roles.id` | PK, `Guid` |
| `Code` | `roles.code` | Отдельное persistable-поле, UNIQUE; не alias |
| `Name` | `roles.name` | Отображаемое имя роли, persistable |
| `NormalizedName` | `roles.normalized_name` | Нормализованное имя, UNIQUE |
| `ConcurrencyStamp` | `roles.concurrency_stamp` | Явный concurrency token |

Правила:

- `Code` и `Name` — разные поля; `Code` не подменяет `Name` и не является неперсистентным alias.
- `roles.name` уже существует в ER rev5.2; отдельное ER-поле для `Name` не требуется.
- `ConcurrencyStamp` хранится в `roles.concurrency_stamp`; автоматическое создание колонки вне ER запрещено.
- `ServiceFlowUser.ConcurrencyStamp` хранится в `users.concurrency_stamp` и также явно настраивается как concurrency token; `SecurityStamp` — отдельное поле и не подменяет concurrency token.
- Имена таблиц задаются явно: `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens`. Стандартные `AspNetUsers`/`AspNetRoles`/`AspNetUserRoles` не используются.
- `roles.code` и `roles.normalized_name` уникальны.
- EF-конфигурация явно помечает `ConcurrencyStamp` как concurrency token.
- `user_roles` использует составной PK `(user_id, role_id)`; имена колонок совпадают с ER.
- Коллекция `ServiceFlowUser.Roles` не является второй таблицей ролей и не маппится; источник членства — только `user_roles`.
- `ServiceFlowClaimsPrincipalFactory` получает роли через `UserManager.GetRolesAsync`/Identity-хранилище, а не из произвольной коллекции.

Если конкретная версия ASP.NET Core Identity потребует поле или таблицу, которых нет в ER rev5.2, работа останавливается и оформляется отдельное ER-изменение. Молчаливое добавление параллельной схемы запрещено.

### 3.5. Проверка статуса при входе и в G5

Наследование от `IdentityUser<Guid>` само по себе не связывает `users.status` с разрешением входа. Поэтому:

- вход разрешён только при `users.status = 'ACTIVE'`;
- при любом другом статусе `SignInManager`/`UserManager` не создаёт аутентифицированную сессию;
- проверка выполняется на сервере до выдачи cookie;
- клиенту возвращается общий отказ без раскрытия статуса учётной записи;
- `LockoutEnd`, `LockoutEnabled` и `AccessFailedCount` продолжают проверяться штатным Identity;
- статус проверяется при каждом входе;
- для G5 статус проверяется в той же транзакции до вычисления и захвата advisory-блокировки: строка пользователя блокируется `FOR SHARE`, затем проверяется `status = 'ACTIVE'` и читается `users.branch_id`; при другом статусе возвращается `401`/`403`, сохранённое тело не возвращается. Далее порядок совпадает с решением и спецификацией: `users` → Customer (если нужен) → проверка прав → `branches` → `lock_key` → advisory;
- G5 не сериализует отзыв `user_branch_access`, `customer_user_accounts` и `branches.is_active`: авторизация актуальна на момент проверки; отзыв после проверки не отменяет текущую команду, но следующая команда проверку не проходит; полная сериализация относится к G7b;
- отзыв cookie и полная политика сессий для остальных endpoint-ов остаются вне этого плана, но G5 не может обойти проверку статуса;
- расширение списка статусов и их семантика фиксируются в G7b.

Для реализации принимается единственное разрешающее значение `ACTIVE`. Это не расширяет RBAC и не заменяет блокировку Identity.

## 4. Выбранный вариант

**Выбран Вариант A.**

`ServiceFlowDbContext` наследует `IdentityDbContext<ServiceFlowUser, ServiceFlowRole, Guid>` и остаётся единственным контекстом для `users`, `branches`, `user_branch_access` и G5-таблицы.

Правила:

- один контекст;
- один набор миграций;
- одни и те же имена таблиц и колонок, что в ER;
- `ServiceFlowUser : IdentityUser<Guid>` с полями `BranchId`, `DisplayName` (маппится на `users.full_name`), `Status`, `CreatedAt`, `UpdatedAt`; отдельное поле `FullName` не вводится;
- `ServiceFlowRole : IdentityRole<Guid>` с полем `Code`;
- коллекция `ServiceFlowUser.Roles` не маппится в отдельную таблицу; членство в ролях — только `user_roles`, а claims ролей формируются через `UserManager`/Identity-хранилище;
- `user_branch_access` — отдельная сущность с составным ключом, не Identity-таблица;
- `UserManager`/`SignInManager` работают через штатные хранилища;
- `InMemoryUserStore` удаляется после переключения, а не сосуществует с БД.

Вариант B (отдельный `IdentityDbContext`) и Вариант C (собственный `IUserStore`) не выбираются: они создают две модели на одну БД или вторую модель пользователей.

## 5. Таблицы, ключи и ограничения

- `users` — PK `id`; UNIQUE `email`, `normalized_email`, `user_name`, `normalized_user_name`; FK `branch_id → branches(id)` с `RESTRICT`.
- `branches` — PK `id`; UNIQUE `code`.
- `user_branch_access` — составной PK `(user_id, branch_id)`; FK на `users`/`branches` с `RESTRICT`; `granted_at` заполняется при выдаче доступа.
- `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens` — стандартные ключи и FK Identity, имена колонок совпадают с ER.
- `roles.code` и `roles.normalized_name` уникальны.
- `users.lockout_end_utc` маппится на свойство `LockoutEnd`; в БД сохраняется UTC.
- Каскадное удаление пользователей, филиалов и членства не включается.

## 6. Последовательность

1. Утвердить Вариант A и настоящий план отдельным решением.
2. Ввести `ServiceFlowUser`, `ServiceFlowRole` и `ServiceFlowDbContext` на `IdentityDbContext`.
3. Создать одну миграцию для `users`, `branches`, `user_branch_access` и Identity-таблиц по ER rev5.2.
4. Добавить идемпотентный seed пользователя, филиала и строки `user_branch_access` для основного филиала с `access_scope IS NULL`; seed-пользователю явно задать `Status = 'ACTIVE'`.
5. Переключить аутентификацию на `UserManager`/`SignInManager`; удалить `InMemoryUserStore`.
6. Проверить login/logout, claims, блокировку и сохранение после перезапуска.
7. Только после этого создавать миграцию ER rev5.3 для `client_idempotency_records`.
8. Получить отдельное разрешение на реализацию G5.

## 7. Тесты

- Login/logout работают через persisted store и сохраняются после перезапуска.
- `user_id` в cookie/claims совпадает с `users.id`.
- Нет второй таблицы пользователей.
- Нет второй таблицы членства в филиалах.
- Все Identity-таблицы ER созданы и используются.
- Таблицы называются `users`/`roles`/`user_roles`/…, а не `AspNetUsers`/`AspNetRoles`/….
- `roles.code` и `roles.name` — разные persisted-поля; `Code` не является alias.
- `roles.normalized_name` уникален; `roles.concurrency_stamp` обновляется как concurrency token.
- `users.concurrency_stamp` обновляется как concurrency token; `security_stamp` остаётся отдельным полем.
- Вход при `users.status = 'ACTIVE'` успешен.
- Вход при `users.status <> 'ACTIVE'` отклоняется без создания cookie и без раскрытия статуса.
- После смены статуса на неактивный следующий вход отклоняется.
- После смены статуса на неактивный уже выданная cookie не даёт выполнить G5-запрос или получить replay: `401`/`403`, без сохранённого тела.
- Конкурентная деактивация: если она зафиксирована раньше, G5 получает `401`/`403`; если G5 удерживает `FOR SHARE`, деактивация ждёт завершения G5, после чего следующий запрос отклоняется.
- `branches` создаётся с `display_timezone`; `user_branch_access` ссылается на существующие строки.
- `users.branch_id` ссылается на существующий филиал.
- FK `RESTRICT` не позволяет удалить пользователя/филиал с ссылками.
- Seed-пользователь идемпотентен, создаётся со статусом `ACTIVE` и может войти.
- Миграция не создаёт G5-таблицу и не расширяет G7b.
- После применения миграции `POST /categories`/`POST /models` всё ещё не опубликованы.

## 8. Критерии приёмки

- Вариант A зафиксирован.
- Одна persisted модель пользователей, совместимая с Identity.
- `users`/`branches`/`user_branch_access` существуют и совпадают с ER rev5.2.
- Login и claims работают; вход разрешён только при `status = 'ACTIVE'`.
- `roles.code`, `roles.name`, `roles.normalized_name`, `roles.concurrency_stamp` и `users.concurrency_stamp` сопоставлены явно.
- G5 не обходит проверку `users.status`: неактивная учётная запись не получает replay.
- Seed идемпотентен.
- FK для G5 возможны.
- G7b не расширена.
- Отдельное разрешение на реализацию получено.

## 9. Что не изменяется

- ER rev5.2/5.3;
- G5-спецификация;
- S0/S0 addenda;
- G7b;
- код, миграции, SQL, Git — до отдельного разрешения.
