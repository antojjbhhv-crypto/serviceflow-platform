# G9 — правила смет (D-09): решение и ER-addendum (rev 1)

- **Дата:** 2026-12-17
- **Gate:** G9 (D-09, правила смет; S0 Decision Register §3)
- **Статус:** Accepted (решение владельца от 2026-12-17)
- **Основание:** ответы владельца: валюта — «евро, проект готовится для Германии», по умолчанию EUR; код валют — ограниченный список; налог на уровне версии; `valid_until` проверяется при согласовании; пересогласование — через отказ/отклонение. M2 §10.13, ADR §2.3.
- **Граница:** фиксирует только правила смет. S4.5 (G9) реализуется в r79. Остальные gates не закрываются.

## 1. Решения

| Вопрос | Решение |
| --- | --- |
| Валюта | Уровень версии сметы. Фиксируется при создании версии, не меняется при добавлении позиций; изменение валюты — только новой версией. По умолчанию **EUR**. |
| Коды валют | Allowlist: `RUB, USD, EUR, CNY, KZT, BYN, UAH, TRY, GBP`; CHECK в БД; новый код — отдельным решением. |
| Налог | На уровне версии: `tax_rate` (0..100, default 0), `tax_amount = round(total * tax_rate / 100, 2)` (half-up), `total_with_tax = total + tax_amount`. Налога на позицию в v1 нет; `tax_rate = 0` — «без налога». `total` (без налога) применяется к `WorkOrder` через `ApplyApprovedEstimate`. |
| `valid_until` | Необязательная UTC-дата версии. При установке (DRAFT) — не в прошлом и не более 365 дней вперёд. При `Approve`/`Reject` версии в `PendingApproval`, если `valid_until < today` → `ESTIMATE_EXPIRED` (409); нужна новая версия. На дату `valid_until` смета ещё действительна. |
| Пересогласование | EST-11 сохраняется: после `APPROVED` новые версии не создаются. Изменение условий — через отказ/отклонение (или новую версию из DRAFT/PENDING/REJECTED при `AwaitingApproval`) → vN+1 → submit/approve. Отдельная команда `RequestRevision` в v1 не вводится. |
| Округление | Half-up на позицию и на налог; `total` — сумма округлённых `line_total` (EST-08); `tax_amount` считается от округлённого `total`. |

## 2. ER-addendum (rev 5.2.4, §4.4.3 `docs/er-diagram.md`)

Миграция `20261217183500_S45EstimateTerms`:

- `estimates` + `tax_rate numeric(5,2) NOT NULL DEFAULT 0`, `tax_amount numeric(18,2) NOT NULL DEFAULT 0`, `total_with_tax numeric(18,2) NOT NULL DEFAULT 0`; backfill `tax_amount = round(total * tax_rate / 100, 2)`, `total_with_tax = total + tax_amount`.
- CHECK: `ck_estimates_currency_allowed`, `ck_estimates_tax_rate_range`, `ck_estimates_tax_consistency`; `ck_estimates_currency_format` удаляется.
- Preflight: при существующих строках с валютой вне allowlist миграция завершается ошибкой до изменения схемы; значения не переписываются (миграции на непустую БД — только после аудита и резервной копии).

## 3. API и команды

- `POST /api/v1/work-orders/{id}/estimates` (Administrator/Dispatcher/Technician) — тело опционально: `{ "currency": "EUR", "taxRate": 19, "validUntil": "2026-12-31" }`; без тела — EUR, 0, null.
- `PUT /api/v1/estimates/{id}/terms` (Administrator/Dispatcher/Technician) — `{ "taxRate": 19, "validUntil": null }`; только `DRAFT`; валюта не меняется.
- `EstimateDto` + `taxRate`, `taxAmount`, `totalWithTax`, `validUntil`.
- События: `EstimateDraftCreated`/`EstimateSubmitted`/`EstimateApproved` включают налоговые поля и `validUntil`; аудит `estimate.terms.updated`.

## 4. Что остаётся открытым

- G8 (S5.4), G4/G6a (S6/S7), G7b/G10/G11/G13 (S8), G6b/G12b (S10), S9, P0–P4.
- Мультивалютные курсы и пересчёт валют в v1 не вводятся; `WorkOrder` хранит суммы в валюте сметы без конвертации.
