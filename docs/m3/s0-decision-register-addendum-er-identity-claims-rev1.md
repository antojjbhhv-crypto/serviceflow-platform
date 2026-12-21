# ServiceFlow — S0 Decision Register Addendum: ER Identity claim keys (rev 1)

- **Тип:** отдельное дополнение к S0 Decision Register r2
- **Статус:** Accepted under owner authorization — 2026-12-13
- **Область:** узкая техническая коррекция ER rev5.2 для соответствия стандартной модели ASP.NET Core Identity 10
- **Основание:** `er-identity-claim-key-amendment-rev1.md`
- **Базовый S0:** r2 остаётся неизменным, SHA256 `22A75E11EF210CDDD999E0380598B2D780251E351F966485B1BE70C8247F597D`

## 1. Принятое уточнение ER

Принята ER Identity claim-key amendment rev1: `user_claims.id` и `role_claims.id` имеют тип `integer`, поскольку `IdentityUserClaim<Guid>.Id` и `IdentityRoleClaim<Guid>.Id` являются `int`; FK на пользователей/роли остаются UUID. Канонический `docs/er-diagram.md` теперь является ER rev5.2.1.

## 2. Identity schema version

Для v1 принят ASP.NET Core Identity schema version 2 с одинаковой runtime/design-time настройкой. Schema version 3 включает passkey store/table; она не включается до отдельного ER-решения. Таблица `AspNetUserPasskeys` не создаётся.

## 3. Связь с G5

Принятые G5 decision rev12, implementation spec rev13, ER proposal rev13, acceptance criteria rev13 и persisted users/branches plan rev7 сохраняют свои исходные SHA256. G5 ER rev5.3 применяется поверх ER rev5.2 с узким ER Identity correction rev5.2.1. Это изменение не расширяет набор G5 endpoint-ов, G7b или S2/S3.

Отдельное уточнение plan rev7 о блокировке `branches.is_active` хранится в `g5-persisted-users-branches-plan-rev7-addendum-identity-and-branch-locks.md`.
