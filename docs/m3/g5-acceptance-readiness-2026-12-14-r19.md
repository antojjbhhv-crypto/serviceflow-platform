# G5 — результат попытки формальной приёмки (2026-12-14, r19)

## Изменение r19

Добавлен HTTP-harness `G5HttpHarness` на `WebApplicationFactory<Program>` (одноразовая БД, реальный pipeline с cookie-аутентификацией, CSRF и перехватом логов) и тесты сценариев 23–29, 44, 53, 62, 80. Для отклонения не-UTF-8 `Content-Type` (включая `charset=utf-16`) до биндинга тела добавлен `G5RequestGuardMiddleware`: G5 create-endpoint'ы помечены `G5EndpointMetadata`, проверка конверта (`Content-Type` → `Accept` → query) выполняется до десериализации, `G5RequestValidation.ValidateEnvelope` выделен отдельно. Фильтр записи каталога оборудования для не-Administrator теперь возвращает `403 role_forbidden` (сценарий 80). Итог: 45 Passed, 0 Failed, 40 Blocked; unit 32/32, integration 119/119.

## Изменение r18

Восстановлена декларация `public partial class Program;` в `src/ServiceFlow.Api/Program.cs` (регресс r17; требуется для `WebApplicationFactory<Program>`). Возвращён пакет `Microsoft.AspNetCore.Mvc.Testing` 10.0.0 в тестовый проект. Восстановлен `G5ConstraintTests` (8 тестов): сценарии 20 (NaN/Infinity/1e400 → `G5Exception`), 21 (строки не NFC-нормализуются, escapes канонизируются), 30 (прямой дубликат → 23505), 32 (удаление связанных users/branches → 23001 RESTRICT), 33 (очистка удаляет только истёкшие записи, customers и audit_logs не затрагиваются), 34–35 (endpoint 2048/2049 байт, пустой и многобайтный `é`). Итог: 34 Passed, 0 Failed, 51 Blocked; integration 106/106.

## Изменение r12

Исправлены только устаревшие причины Blocked для сценариев 60, 65 и 69: Contact-схема реализована, поведенческая приёмка по-прежнему требует harness. Код и архивы r6–r11 не изменялись.

## Изменение r17

Усилены доказательства без изменения количества Passed: сценарий 7 дожидается всех задач после освобождения барьера; сценарий 11 проверяет исходные 400/422 через `G5Exception`, а не подмену на 500; сценарий 13 дополнительно принимает 200; сценарий 14 проверяет статус, тело, ETag и заголовки; сценарий 15 перебирает все запрещённые заголовки и CR/LF; сценарий 17 проверяет CHECK resource pair напрямую в PostgreSQL.

## Изменение r16

Добавлены тесты `G5ResponseStorageTests` для сценариев 11–18: только 2xx, 400/422 без записи, лимит 64 KiB, запрещённые заголовки, resource pair, replay байтов/заголовков, CHECK `response_status` и TTL 168 часов. Сценарий 7 усилен реальными `BranchId` и барьером одновременного выполнения трёх вызовов.

## Изменение r15

Добавлены сценарии 7 (независимость ключа между пользователями, филиалами и GLOBAL) и 8 (истёкшая запись и конкурентный захват). Тесты с `TaskCompletionSource` теперь освобождают первый вызов в `finally` и ограничены `WaitAsync`. Гонка сценариев 1–2 и 6 сохранена.

## Изменение r14

Усилены сценарии 1–2: теперь работают два настоящих G5-вызова одновременно, первый удерживает advisory-блокировку в business delegate, второй получает `503 idempotency_key_busy` с `Retry-After: 1`; после завершения первого проверяются ровно один бизнес-эффект и одна запись идемпотентности. Добавлен сценарий 6 (разные ключи не блокируют друг друга). `G5Harness` освобождает disposable-БД при сбое миграции или seed. Исправлена устаревшая фраза об отсутствии новых тестов.

## Изменение r13

Создан `G5Harness` с независимыми PostgreSQL-транзакциями и добавлены тесты `G5LockingTests` для сценариев 1–5, 9 и 10. Остальные сценарии по-прежнему Blocked до появления соответствующих harness-пакетов.

## Метод

Проверены принятые критерии `g5-idempotency-acceptance-criteria-rev13.md` (85 сценариев), существующий код и все автоматические тесты. На реальном PostgreSQL 18 выполнены:

- unit-тесты: 32/32;
- integration-тесты: 119/119;
- из них G5-примитивы: `G5PrimitiveTests` (9 тестов);
- Contact-схема: `CustomerContactSchemaTests` (3 теста: сценарии 70, 74, 79);
- `G5LockingTests` (10 тестов: сценарии 1–10);
- `G5ResponseStorageTests` (6 тестов: сценарии 11–18);
- `G5ConstraintTests` (8 тестов: сценарии 20, 21, 30, 32–35);
- `G5FingerprintTests` (3 теста: сценарий 44);
- `G5HttpRequestValidationTests` (7 тестов: сценарии 23–27, 53, 62);
- `G5HttpReplayTests` (3 теста: сценарии 28, 29, 80);
- проверки модели Identity, миграций и seed.

G5 acceptance-тесты добавлены в r13 и расширены в r14–r19. Сценарий считается `Passed` только при наличии прямого автоматического доказательства; при отсутствии harness — `Blocked`; при противоречии схеме — `Failed`.

## Итог

| Статус | Количество |
|---|---:|
| Passed | 45 |
| Failed | 0 |
| Blocked | 40 |
| **Всего** | **85** |

**G5 не закрыт.** Формальные статусы S0/G5/S2/S3/S4 и Gate R1 не менялись.

## Критические блокеры

1. **Harness реализован для 45 из 85 сценариев.** `G5LockingTests` и `G5ResponseStorageTests` покрывают 1–18; `G5ConstraintTests` — 20, 21, 30, 32–35; `G5FingerprintTests` — 44; `G5HttpRequestValidationTests` и `G5HttpReplayTests` на `WebApplicationFactory<Program>` — 23–29, 53, 62, 80.
2. **Contact-схема реализована.** Добавлена миграция `20261214164601_AddCustomerContacts`: таблица `customer_contacts`, уникальность `(customer_id, id)`, `contact_id` в `customer_user_accounts`, UNIQUE `(contact_id)` и составной FK с `RESTRICT`. Сценарии 70, 74, 79 теперь проходят; Contact-части 60, 65, 69 всё ещё требуют harness.
3. **Оставшиеся 40 сценариев требуют новых harness-пакетов.** savepoint/23505 и EF (36–40, 49–50, 54–55), конкурентные порядки блокировок и Identity-полей (31, 52, 56–58, 64, 66–67, 71–73, 82, 84–85), replay/очистка/доступ (59, 75–78), Identity и cookie (45–48), branch-инварианты Customer/Contact/ServiceRequest (60–61, 65, 69, 81, 83), минимальная авторизация на уровне G5 (68), политика резервного копирования (63).

## Матрица 85 сценариев

| # | Краткое содержание | Статус | Доказательство / причина |
|---:|---|---|---|
| 1 | Один ключ и тело: busy, один эффект | **Passed** | `Same_key_and_body_is_busy_while_first_request_is_in_flight` (два реальных G5-вызова, один эффект) |
| 2 | Один ключ, другое тело: busy, не 409 | **Passed** | `Same_key_with_other_body_is_busy_not_conflict_while_first_request_is_in_flight` (два реальных G5-вызова) |
| 3 | Завершённый запрос: replay | **Passed** | `Completed_request_replays_without_second_effect` |
| 4 | Завершённый запрос: 409 | **Passed** | `Completed_request_with_other_body_conflicts` |
| 5 | Откат и повтор | **Passed** | `Rolled_back_request_leaves_no_record_and_can_be_retried` |
| 6 | Разные ключи не блокируют | **Passed** | `Different_keys_are_not_blocked_by_each_other` |
| 7 | Один ключ у разных пользователей/филиалов/global | **Passed** | `Same_key_is_independent_across_users_branches_and_global_scope` |
| 8 | Истёкшая запись и конкурентный захват | **Passed** | `Expired_record_allows_new_capture_and_concurrent_request_is_busy` |
| 9 | Освобождение advisory при commit/rollback | **Passed** | `Advisory_lock_is_released_after_commit_and_rollback` |
| 10 | Pre-advisory 55P03 → 503 concurrent_update | **Passed** | `Pre_advisory_lock_timeout_is_concurrent_update` |
| 11 | 400/422 не оставляет запись | **Passed** | `Non_success_outcome_rolls_back_business_change_and_saves_no_record`: `G5Exception` 400/422 сохранена, эффекта и записи нет |
| 12 | Сохраняются только 2xx | **Passed** | non-success rollback + `Completed_request_replays_without_second_effect` |
| 13 | CHECK response_status | **Passed** | `Response_status_check_and_expiry_are_enforced`: 200 и 299 принимаются, 199/300/599 отклоняются |
| 14 | Байты тела и заголовки replay | **Passed** | `Replay_preserves_body_and_allowed_headers`: статус, тело, ETag и заголовки |
| 15 | Запрещённые заголовки не сохраняются | **Passed** | `Forbidden_header_and_partial_resource_are_rejected`: Set-Cookie, Date, Server, Connection, Content-Length, Transfer-Encoding и CR/LF |
| 16 | Ответ > 64 KiB откатывает транзакцию | **Passed** | `Oversized_response_rolls_back_business_change_and_saves_no_record` |
| 17 | resource_type/resource_id оба NULL или оба заполнены | **Passed** | `Resource_pair_check_constraint_is_enforced_in_postgresql` (прямой CHECK) |
| 18 | expires_at = created_at + 168h | **Passed** | `Response_status_check_and_expiry_are_enforced` |
| 19 | Дублирующиеся JSON-ключи → 400 | **Passed** | `Canonical_json_rejects_duplicate_properties` |
| 20 | NaN/Infinity и выход за IEEE 754 → 400 | **Passed** | `Non_finite_or_out_of_range_numbers_are_rejected`: `1e400`, `NaN`, `Infinity` → `G5Exception` |
| 21 | JCS различает строки без NFC-нормализации | **Passed** | `Unicode_strings_are_not_nfc_normalized_but_escapes_are_canonicalized`: «é» ≠ «e\u0301», «é» = «\u00e9» |
| 22 | -0 и числа по RFC 8785 | **Passed** | `Canonical_json_matches_rfc8785_numbers` |
| 23 | Content-Type нормализация | **Passed** | `Content_type_case_and_whitespace_normalize_identically`: «Application/JSON; charset=UTF-8» → 201; replay с «application/json ;\tCHARSET=utf-8» → 201 с тем же телом; «APPLICATION/JSON» → 201 |
| 24 | Иной charset → 415 | **Passed** | `Non_utf8_charset_is_rejected_with_415_without_capturing_the_key`: iso-8859-1, utf-16, windows-1251 → 415; без ключа тоже 415; utf-8 → 201 |
| 25 | Неподдерживаемый Accept → 406 до захвата | **Passed** | `Unsupported_accept_is_rejected_with_406_before_key_capture`: text/html, application/xml, application/json, text/html, */* → 406 до проверки ключа; тот же ключ затем 201 |
| 26 | Query на G5-endpoint → 400 | **Passed** | `Query_on_g5_endpoint_is_rejected_with_400_and_captures_no_key`: ?x=1 на /customers и ?foo=bar на /equipment/categories → 400 validation_error; ключ не захвачен |
| 27 | Длина и символы Idempotency-Key | **Passed** | `Idempotency_key_length_characters_and_ows_are_validated_and_raw_key_is_not_logged`: 15/129, внутренний пробел, 0x01, не-ASCII, нет ключа → 400; 16, 128 и OWS-паддинг → 201; сырой ключ отсутствует в логах |
| 28 | Отзыв доступа до replay | **Passed** | `Revoked_branch_access_before_replay_returns_403_without_stored_body`: после удаления user_branch_access повтор → 403 branch_access_denied без Location и сохранённого тела; после восстановления → replay 201 |
| 29 | Replay без нового события/outbox/аудита | **Passed** | `Replay_creates_no_new_audit_outbox_or_domain_events`: replay 201 и 409 с другим телом не меняют customers=1, audit_logs=1, outbox_events=1, records=1 |
| 30 | Прямой дубликат отклоняется уникальным индексом | **Passed** | `Direct_duplicate_record_is_rejected_by_unique_index`: прямой INSERT дубликата → 23505 |
| 31 | Коллизия lock_key | Blocked | Нет harness |
| 32 | FK users/branches с RESTRICT | **Passed** | `Deleting_referenced_user_or_branch_is_restricted`: DELETE branch и user → 23001 RESTRICT |
| 33 | Очистка только истёкших записей | **Passed** | `Cleanup_removes_only_expired_records`: удалена 1 истёкшая запись; активная запись, customers и audit_logs сохранены |
| 34 | endpoint длиной 1 и 2048 байт | **Passed** | `Endpoint_length_constraint_accepts_2048_bytes_and_rejects_2049`: 2048 байт — ok; 2049 и пустая строка → CHECK 23514 |
| 35 | Многобайтный endpoint | **Passed** | `Endpoint_length_constraint_accepts_2048_bytes_and_rejects_2049`: 1024×«é» (2048 байт) — ok; +1 байт → CHECK 23514 |
| 36 | 23505 после бизнес-вставки: savepoint rollback | Blocked | Нет harness |
| 37 | 23505 при активной записи | Blocked | Нет harness |
| 38 | 23505 при истёкшей записи | Blocked | Нет harness |
| 39 | 23505 по другому constraint | Blocked | Нет harness |
| 40 | ROLLBACK TO SAVEPOINT сохраняет advisory | Blocked | Нет harness |
| 41 | Векторы lock_key 1–4 | **Passed** | `Lock_key_matches_vector_1..4` |
| 42 | Асимметричный вектор 4 | **Passed** | `Lock_key_matches_vector_4` |
| 43 | Векторы fingerprint 1–2 | **Passed** | `Fingerprint_matches_vector_1..2` |
| 44 | Query/route/header/JCS меняют fingerprint | **Passed** | `Query_route_endpoint_header_and_body_changes_alter_the_fingerprint`, `Significant_headers_are_normalized_and_sorted_before_hashing`, `Non_significant_headers_do_not_change_the_fingerprint_and_production_query_is_rejected`: query/route/endpoint/заголовок/JCS-тело меняют fingerprint; traceparent, Request-Id и регистр Accept — нет; query на production endpoint → 400 до fingerprint |
| 45 | roles.code/name, claims из user_roles | Blocked | Проверяется mapping полей, не claims/поведение |
| 46 | users.concurrency_stamp vs security_stamp | Blocked | Проверяется mapping, не конкурентное обновление |
| 47 | Вход только при ACTIVE | Blocked | Проверяется только `CanSignInAsync`, не cookie/статус |
| 48 | Cookie при status <> ACTIVE | Blocked | Нет harness |
| 49 | EF Core после 23505: новый DbContext, та же транзакция | Blocked | Нет harness |
| 50 | Внешний вызов не выполняется до commit | Blocked | Нет harness |
| 51 | Имена Identity-таблиц users/roles/user_roles | **Passed** | `IdentityModelTests` и миграционный тест |
| 52 | Конкурентная деактивация пользователя | Blocked | Нет harness |
| 53 | Два заголовка Idempotency-Key | **Passed** | `Two_idempotency_key_headers_are_rejected_while_ows_is_trimmed`: два значения → 400 idempotency_key_invalid; OWS-паддинг → 201 и replay по обрезанному ключу; внутренний пробел → 400 |
| 54 | ROLLBACK TO SAVEPOINT и DbContext/DbConnection | Blocked | Нет harness |
| 55 | EF retry внутри G5 отключён | Blocked | Нет harness |
| 56 | Отзыв доступа и сериализация блокировок | Blocked | Нет harness |
| 57 | Параллельное обновление Identity-полей | Blocked | Нет harness |
| 58 | Ранние выходы закрывают транзакцию и блокировки | Blocked | Нет harness |
| 59 | Replay прекращается через 168 часов | Blocked | Нет harness |
| 60 | Target-филиал для Customer/Contact/ServiceRequest | Blocked | Нет harness; Contact schema implemented, behavioral acceptance requires dedicated harness |
| 61 | Неизменяемость customers.branch_id | Blocked | Нет harness |
| 62 | Запятая в Idempotency-Key и объединение заголовков | **Passed** | `Comma_in_key_and_proxy_joined_headers_are_rejected`: запятая, значение «key, key» после объединения и два заголовка → 400 idempotency_key_invalid; контрольный ключ без запятой → 201 |
| 63 | Удаление не очищает backup/WAL | Blocked | Нет harness (политика G11) |
| 64 | Конкурентная смена users.branch_id в двух порядках | Blocked | Нет harness |
| 65 | ServiceRequest.branch_id = customers.branch_id | Blocked | Нет harness; Contact schema implemented, behavioral acceptance requires dedicated harness |
| 66 | Неактивный филиал → 409 branch_inactive | Blocked | Нет harness |
| 67 | Pre-advisory FOR SHARE timeout → 503 | Blocked | Нет harness |
| 68 | Минимальная авторизация 403 | Blocked | Нет harness |
| 69 | Единый источник домашнего филиала Customer | Blocked | Нет harness; Contact schema implemented, behavioral acceptance requires dedicated harness |
| 70 | Физические таблицы и UNIQUE contact_id | **Passed** | `Physical_contact_schema_and_constraints_exist`: `customer_contacts`, UNIQUE `(customer_id, id)`, UNIQUE `(contact_id)` |
| 71 | Несколько ожиданий lock_timeout | Blocked | Нет harness |
| 72 | SET LOCAL lock_timeout после pre-advisory | Blocked | Нет harness |
| 73 | Отзыв customer_user_accounts | Blocked | Нет harness |
| 74 | Составной FK customer_contacts | **Passed** | `Contact_of_another_customer_is_rejected_by_composite_foreign_key` (23503) |
| 75 | access_scope IS NOT NULL не даёт доступ | Blocked | Нет harness |
| 76 | Customer с users.branch_id IS NULL | Blocked | Нет harness |
| 77 | Retry после истёкшей записи | Blocked | Нет harness |
| 78 | Seed-строка основного филиала | Blocked | Наличие строки проверяется seed-тестом; 403 без строки не проверяется |
| 79 | customer_user_accounts.contact_id IS NULL | **Passed** | `Null_contact_id_binds_the_account_to_the_whole_customer` |
| 80 | Роли на POST /categories и /models | **Passed** | `Catalog_create_endpoints_require_administrator_role`: Administrator → 201 на категорию и модель; Dispatcher, Manager, Customer → 403 role_forbidden на оба endpoint; records/categories/models не изменились |
| 81 | Смена основного филиала X→Y | Blocked | Нет harness |
| 82 | Конкурентное переназначение филиала | Blocked | Нет harness |
| 83 | Последовательная защита основной строки доступа | Blocked | Нет harness |
| 84 | Конкурентный отзыв дополнительного доступа | Blocked | Нет harness |
| 85 | Первоначальное назначение атомарно | Blocked | Seed-тесты частично покрывают; полный rollback-сценарий не проверен |

## Что нужно для следующего раунда

1. Расширить `G5Harness` управляемыми транзакциями и синхронизацией (barrier/latch, savepoint, ROLLBACK, второй DbContext/соединение) для сценариев 31, 36–40, 49–50, 54–55.
2. Добавить harness-пакеты для конкурентных сценариев (52, 56–58, 64, 66–67, 71–73, 82, 84–85), Identity и cookie (45–48), branch-инвариантов (60–61, 65, 69, 81, 83), replay/доступа (59, 68, 75–78) и политики G11 (63).
3. После каждого пакета фиксировать Passed/Failed/Blocked и выпускать ревизию.
4. Только после 85/85 обновлять формальный статус G5.

## Ограничения

- DLQ replay, dashboard на event projection, административное управление Customer membership и тесты Decimal NaN/Infinity для retry-заголовка analytics не входили в этот раунд.
- Никакие G5-документы, r6–r9 и замороженные компоненты не изменялись.
- В r19 изменены только API-компоненты G5: добавлен `G5RequestGuardMiddleware`, G5 create-endpoint'ы помечены `G5EndpointMetadata`, а фильтр записи каталога оборудования возвращает код `role_forbidden` для не-Administrator.
