# ER rev5.2 — Identity claim-key amendment (rev 1)

- **Тип:** узкое дополнение к принятому ER rev5.2; применяется как ER rev5.2.1
- **Статус:** Accepted under owner authorization — 2026-12-13
- **Основание:** явное разрешение владельца «даю разрешение на все что нужно» и проверка контракта ASP.NET Core Identity 10
- **Предыдущий baseline:** ER rev5.2, 50 540 байт, SHA256 `1EA012D7CA16E99F886338874B85FA0769CBEA9184DE95CA2869FCAF6E07AF21`
- **Область:** только типы технических PK `user_claims.id` и `role_claims.id`; остальные сущности и связи ER rev5.2 неизменны

## 1. Решение

В диаграмме ER rev5.2 типы `user_claims.id` и `role_claims.id` ошибочно указаны как `uuid`. Для стандартной модели ASP.NET Core Identity 10 тип свойства `Id` у `IdentityUserClaim<TKey>` и `IdentityRoleClaim<TKey>` — `int`, независимо от `TKey` пользователя/роли. При этом `user_claims.user_id` и `role_claims.role_id` по-прежнему UUID и ссылаются на `users.id`/`roles.id`.

Принята следующая коррекция:

| Таблица | Было в диаграмме rev5.2 | Принято в rev5.2.1 | FK |
|---|---|---|---|
| `user_claims` | `uuid id PK` | `integer id PK` | `uuid user_id → users.id` |
| `role_claims` | `uuid id PK` | `integer id PK` | `uuid role_id → roles.id` |

Это технические Identity-строки, а не доменные сущности; их surrogate key не используется как доменный идентификатор.

## 2. Identity schema version

Для ASP.NET Core Identity 10 в v1 явно устанавливается `IdentityOptions.Stores.SchemaVersion = IdentitySchemaVersions.Version2` и то же значение применяется при design-time построении EF-модели. Schema version 3 включает passkey-хранилище `AspNetUserPasskeys`; passkey-функциональность не входит в ER rev5.2/v1 и остаётся отложенной до отдельного решения и ER-изменения. Не создавать скрытую таблицу passkeys.

## 3. Границы

- `users.id`, `roles.id`, `user_roles.user_id`, `user_roles.role_id`, `user_claims.user_id`, `role_claims.role_id`, `user_logins.user_id`, `user_tokens.user_id` сохраняют UUID.
- `user_claims.id` и `role_claims.id` становятся integer.
- Все имена Identity-таблиц, кроме типа этих двух PK, остаются прежними: `users`, `roles`, `user_roles`, `user_claims`, `role_claims`, `user_logins`, `user_tokens`.
- Это дополнение не вводит `AspNetUserPasskeys`, не расширяет G7b, не меняет G5 endpoint scope.
- Базовый S0 Decision Register r2 не переписывается; принятие отражается отдельным addendum.

## 4. Применение

Канонический `docs/er-diagram.md` обновлён до ER rev5.2.1: только два типа PK изменены с `uuid` на `integer`, а в принципе Identity явно зафиксирована выбранная schema version 2. Новый размер и SHA256 файла указаны в S0 addendum Identity claims rev1.
