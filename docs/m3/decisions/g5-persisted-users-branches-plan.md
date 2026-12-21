# G5 — предпосылка: persisted users и branches

- **Тип:** проект отдельной инфраструктурной работы; не является реализацией
- **Статус:** Proposed; требуется отдельное разрешение
- **Дата:** 2026-12-12
- **Связь:** G5, ER rev5.3, ASP.NET Core Identity
- **Границы:** только план. Код, миграции, SQL, ER, S0, G7b и Git не изменяются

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

## 3. Варианты

### Вариант A — Identity EF stores в одном контексте

`ServiceFlowDbContext` становится `IdentityDbContext<ServiceFlowUser, IdentityRole<Guid>, Guid>` или используется отдельный `IdentityDbContext` на той же БД. Таблицы Identity маппятся на имена ER: `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens`.

Плюсы:

- один источник пользователей;
- стандартные `UserManager`/`SignInManager`;
- `user_id` совпадает с Identity;
- меньше собственного кода.

Минусы:

- меняется контекст/миграции S1;
- нужно аккуратно сопоставить схему Identity с ER;
- `ServiceFlowUser` уже имеет `Roles`, требуется совместимость.

### Вариант B — отдельный IdentityDbContext на той же БД

Отдельный контекст для Identity, тот же connection string, таблицы `users`/`roles` и т.д.

Плюсы:

- меньше вмешательства в `ServiceFlowDbContext`.

Минусы:

- две модели на одну БД;
- риск двух конкурирующих миграций;
- G5-таблица в другом контексте не может иметь FK в Identity-таблицу без общей схемы/миграций.

### Вариант C — собственный EF `IUserStore`

Собственная реализация `IUserStore` поверх таблицы `users`.

Плюсы:

- полный контроль схемы.

Минусы:

- много кода;
- легко получить вторую модель пользователей;
- риск расхождения с Identity.

**Рекомендация:** Вариант A или B при условии единой схемы и единого набора миграций; Вариант C — только если Identity-схема несовместима. Решение фиксируется до кода.

## 4. Таблицы

Минимально:

- `users` — Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnd, LockoutEnabled, AccessFailedCount;
- `roles`, `user_roles` — Identity-роли;
- `user_claims`, `role_claims`, `user_logins`, `user_tokens` — по необходимости;
- `branches` — Id, Code, Name, DisplayTimezone, IsActive, CreatedAt;
- `user_branch_access` — UserId, BranchId, составной PK.

`branches.code` уникален; `user_branch_access` — FK на `users`/`branches` с `RESTRICT`.

## 5. Последовательность

1. Согласовать вариант A/B/C и владельца Identity-схемы.
2. Создать миграции Identity/`users`/`branches`/`user_branch_access`.
3. Перенести seed-пользователя из in-memory в БД.
4. Проверить login/logout/claims через `UserManager`.
5. Только после этого создавать ER rev5.3 и FK G5.
6. G5-таблица ссылается на реальные `users`/`branches`.

## 6. Тесты

- Login/logout работают через persisted store.
- `user_id` в cookie/claims совпадает с `users.id`.
- Нет второй таблицы пользователей.
- `branches` создаётся, `user_branch_access` ссылается на существующие строки.
- FK `RESTRICT` не позволяет удалить пользователя/филиал с ссылками.
- Seed-пользователь идемпотентен.
- G5-таблица может сослаться на persisted `user_id`/`branch_id`.
- G7b-политики не появляются.

## 7. Критерии приёмки

- одна persisted модель пользователей, совместимая с Identity;
- `users`/`branches`/`user_branch_access` существуют;
- login и claims работают;
- seed идемпотентен;
- FK для G5 возможны;
- G7b не расширена;
- отдельное разрешение на реализацию получено.

## 8. Что не изменяется

- ER rev5.2/5.3;
- G5-спецификация;
- S0/S0 addenda;
- G7b;
- код, миграции, SQL, Git — до отдельного разрешения.
