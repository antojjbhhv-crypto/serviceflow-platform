# G5 persisted users/branches plan rev7 — implementation clarification addendum (rev 1)

- **Тип:** уточнение к принятому плану rev7; не переписывает исходный файл
- **Статус:** Accepted under owner authorization — 2026-12-13
- **Основание:** явное разрешение владельца «даю разрешение на все что нужно»; сверка принятого decision rev12 и implementation spec rev13
- **Применимый план:** `g5-persisted-users-branches-plan-rev7.md`, SHA256 `D4CF5311A7DE993F8C505D55063600BBE7F821F34BD984A1A782B9FEBABBB8C9`
- **Границы:** уточняет реализационные предпосылки Identity 10 и семантику блокировки филиала; не изменяет G5 endpoints, RBAC G7b, S2/S3 или G5 transaction contract

## 1. Расхождение по активности филиала

Фразу plan rev7 §3.5 о том, что G5 «не сериализует ... `branches.is_active`», читать как некорректную и заменённую настоящим уточнением.

G5 rev12 §3 и spec rev13 §2.1/§5.2 имеют приоритет:

- G5 получает `branches FOR SHARE` до advisory-блокировки и проверяет `is_active`;
- конкурентная деактивация/изменение этой строки требует конфликтующей блокировки и ждёт завершения G5;
- если деактивация зафиксирована раньше, G5 видит `is_active = false` и возвращает `409 branch_inactive`;
- отзыв дополнительной строки `user_branch_access` не сериализуется с G5, потому что G5 читает её обычным SELECT без row lock;
- отзыв `customer_user_accounts` после проверки не отменяет текущую команду и не сериализуется с ней в G5 v1.

Следовательно, три случая не смешиваются: дополнительный доступ — без сериализации; основной филиал — защищён через `users FOR UPDATE`; активность самого филиала — защищена `branches FOR SHARE`.

## 2. ASP.NET Core Identity 10

Для реализации Variant A закрепляется:

- `ServiceFlowUser` и `ServiceFlowRole` находятся в Infrastructure identity/persistence assembly, чтобы Infrastructure не ссылался на API; API использует эти типы через уже существующую ссылку на Infrastructure.
- `ServiceFlowDbContext` наследует `IdentityDbContext<ServiceFlowUser, ServiceFlowRole, Guid>` и остаётся единственным EF-контекстом.
- `IdentityOptions.Stores.SchemaVersion = IdentitySchemaVersions.Version2` задаётся одинаково в runtime и design-time. Schema version 3 включает passkey store/table; passkeys в v1 не выбираются и требуют отдельного ER-решения.
- `IdentityUserClaim<Guid>.Id` и `IdentityRoleClaim<Guid>.Id` имеют тип `int`; `UserId`/`RoleId` остаются `Guid`. Применяется ER Identity claim-key amendment rev1 (ER rev5.2.1).
- В Identity-конфигурации явно задаются физические имена таблиц/колонок ER и `DeleteBehavior.Restrict`; стандартные `AspNet*` имена и каскадное удаление не допускаются.
- `roles.code` и `roles.name` остаются разными persisted-полями; `roles.concurrency_stamp` и `users.concurrency_stamp` остаются concurrency tokens.

## 3. Неизменяемые границы

G5 decision rev12 и spec rev13 остаются нормативными и не изменяются. G5 ER proposal rev13 применяется поверх ER rev5.2 с этим узким дополнением ER rev5.2.1; схема `client_idempotency_records` не меняется. Gate R1, G7b и блокировки S2/S3 сохраняются.
