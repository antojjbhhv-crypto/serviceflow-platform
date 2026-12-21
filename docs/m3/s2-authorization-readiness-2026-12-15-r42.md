# ServiceFlow — S2 authorization readiness (r42)

- **Дата:** 2026-12-15
- **База:** r41 (`serviceflow-platform-v0.1-r41-2026-12-14.zip`, SHA256 `b47beb4fbf6cc1dc0d0ca7c7f25d084d2312228d0e7bf42ce0afdb3d0ace4508`)
- **Решение владельца:** `docs/m3/s0-decision-register-addendum-s1-complete-s2-authorized-rev1.md`
- **Статус S1:** Complete (S1.1–S1.7)
- **Статус S2:** Authorized; реализация в r42 не начиналась
- **Объём:** S2.1–S2.5 Roadmap rev0.4 с ограничениями настоящего документа и addendum владельца

## 1. Статус этапов и gates

| Область | Статус | Основание / граница |
| --- | --- | --- |
| S0 | Complete (planning) | S0 Exit Protocol и принятые addenda |
| G5 | Closed | Решение владельца, r38 |
| S1.1–S1.7 | Complete | Доказательства r39, r40, r41; решение владельца от 2026-12-15 |
| S2 | Authorized | Отдельное разрешение владельца от 2026-12-15; S2.1 следующий шаг |
| G3 | Accepted | G3 rev3; канонический ER `docs/er-diagram.md` — Accepted rev5.2.1, applied 2026-12-13; миграция `AddEquipmentCatalogActivity` содержит `is_active` для Category/Model |
| G5 | Closed | Идемпотентность принятых create-команд |
| G7a | Satisfied | Реализован в S1.6: Identity, cookie, CSRF, роли |
| G15 | Accepted | S0 addendum, G15 rev11 |
| G7b | Not accepted | Полная RBAC/branch/customer matrix не входит в S2 authorization |
| Gate R1 | Closed | `RegisterAsset` и `POST /api/v1/assets` запрещены |
| S3/S4/S5+ | Not authorized | Нужны последующие решения и gates Roadmap |

## 2. Подтверждение завершения S1

- S1.1: `docs/m3/s1.1-baseline-evidence-2026-12-15.md` (r39).
- S1.2: `docs/m3/s1.2-shared-kernel-evidence-2026-12-15.md` (r40).
- S1.3–S1.7: `docs/m3/s1.3-s1.7-evidence-2026-12-15.md` (r41).
- Build Release: 0 предупреждений, 0 ошибок.
- Unit: 32/32 passed.
- Integration: 180/180 passed (Architecture 42, Contract 10, Persistence 15, Idempotency 108, Equipment 3, Operations 1, Time 1).
- S1.4b: GitHub Actions проверен статически; публикация и удалённый запуск не выполнялись. По Roadmap rev0.4 это не блокирует закрытие S1; для этих действий требуется отдельное разрешение.

## 3. Разрешённая область S2

| Подэтап | Можно начинать | Ограничения |
| --- | --- | --- |
| S2.1 — Customer/Contact/CustomerUserAccount persistence | Да | Только хранение, составные FK, partial unique и интеграционные тесты. Публичное управление CustomerUserAccount остаётся за пределами S2 до G7b. |
| S2.2 — Customer profile/contacts | Частично | Профиль Customer и G7a-защищённые команды разрешены. Contact write endpoint и `CustomerContactAdded` остаются за отдельным решением. |
| S2.3 — Category/Model/Asset persistence | Да | Использовать ER rev5.2.1; не создавать альтернативную схему. |
| S2.4 — Equipment commands/API | Частично | G3 rev3 обязателен; CAT-03 category move не входит в v1. `RegisterAsset` и `POST /api/v1/assets` заблокированы Gate R1. |
| S2.5 — Customer + Equipment flow | Частично | Разрешены тесты и demo в пределах доступных команд; полный сценарий, требующий новой регистрации Asset, ждёт Gate R1. |

## 4. Сохраняющиеся ограничения

1. **Contact endpoint:** `POST /api/v1/customers/{id}/contacts` продолжает регистрироваться только в `G5Testing` при `Features:CustomerContactEndpoint=true`; default `false`; в Production — `404`. S2 authorization не снимает это ограничение.
2. **`CustomerContactAdded`:** событие не включать до отдельного согласования его контракта и эмиссии.
3. **Gate R1:** не реализовывать и не включать `RegisterAsset`/`POST /api/v1/assets`; обход запрещён.
4. **G7b:** полная RBAC не принята; API управления CustomerUserAccount не открывать.
5. **G3:** строго соблюдать G3 rev3: `is_active`, транзакции и порядок блокировок, bottom-up deactivation, `ON DELETE RESTRICT`, глобальную уникальность. Перемещение категории CAT-03 исключено до отдельного согласования.
6. **G11:** локальное доказательство не закрывает Production RPO/RTO, archive_mode, внешнее WAL-хранилище, календарный retention и physical PITR.
7. **Git/CI:** commit/push/merge/PR, публикация и удалённый запуск GitHub Actions остаются отдельными разрешениями.

## 5. Следующий технический шаг

Начать **S2.1 — Customer/Contact/CustomerUserAccount persistence (только хранение)**:

- сверить текущий ER rev5.2.1 и M2-контракты для Customer/Contact/CustomerUserAccount;
- зафиксировать точный состав составных FK, UNIQUE и partial unique;
- инвентаризировать существующие таблицы/миграции и тестовую инфраструктуру;
- подготовить отдельные integration tests на одноразовой PostgreSQL;
- не добавлять публичные CustomerUserAccount APIs, не открывать Contact endpoint, не включать `CustomerContactAdded`, не реализовывать обход Gate R1;
- перед изменением production-кода — представить план миграции и тестов в границах S2.1.

## 6. Границы r42

r42 — документальная ревизия: добавлены только настоящее S0 Decision Register Addendum и этот readiness-файл, обновлён `integrity/manifest.sha256`. Код, SQL, миграции, тесты, ER, Roadmap, шесть принятых G5-документов и архив r41 не изменялись. Никакие S2-команды в r42 не реализованы.
