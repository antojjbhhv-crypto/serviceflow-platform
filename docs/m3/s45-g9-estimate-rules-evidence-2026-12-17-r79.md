# ServiceFlow r79 — G9 (D-09) правила смет / S4.5

- **Ревизия:** r79 (review candidate), 2026-12-17
- **База:** r78 (`A:\serviceflow-platform-v0.1-r78-2026-12-17.zip`)
- **Основание:** план владельца (блок B «G9 — полноценные сметы») и решение владельца от 2026-12-17 (`docs/m3/decisions/g9-estimate-rules-decision-rev1.md`): валюта версии по умолчанию EUR (проект для Германии), allowlist валют, налог на уровне версии, `valid_until` проверяется при согласовании, пересогласование через отказ/отклонение.
- **Статус:** кандидат на ревью; **не v1.0.0**; техническая готовность — да, формальное принятие — отдельно. Остальные gates не закрываются.

## 1. Что реализовано

### 1.1. Домен `Estimate`

- `DefaultCurrency = "EUR"`; `AllowedCurrencies` = RUB, USD, EUR, CNY, KZT, BYN, UAH, TRY, GBP (регистронезависимый ввод, нормализуется в верхний регистр); валюта фиксируется на версии и API не меняет её.
- `TaxRate` (default 0, 0..100, 2 знака), `TaxAmount = round(Total * TaxRate / 100, 2)` (half-up), `TotalWithTax = Total + TaxAmount`; пересчёт при каждом изменении состава позиций и налоговой ставки; `total` остаётся суммой округлённых `line_total`.
- `SetTaxRate(rate)` и `SetValidUntil(date, today)` — только в `DRAFT`; `valid_until` не в прошлом и не более 365 дней вперёд (`MaxValidityDays = 365`).
- `IsExpired(today)`; `Approve` проверяет `valid_until < approvedAt(UTC date)` → `InvalidOperationException` с `ESTIMATE_EXPIRED` (409); `Reject(reason, today?)` — такое же правило. На дату `valid_until` версия действительна. После `APPROVED` новые версии не создаются (EST-11).

### 1.2. Схема

- Миграция `20261217183500_S45EstimateTerms` (24-я): + `tax_rate numeric(5,2) NOT NULL DEFAULT 0`, `tax_amount numeric(18,2) NOT NULL DEFAULT 0`, `total_with_tax numeric(18,2) NOT NULL DEFAULT 0`; backfill `UPDATE estimates SET tax_amount = round(total * tax_rate / 100, 2), total_with_tax = total + round(total * tax_rate / 100, 2)`; preflight-DO блок: существующие строки с `currency` вне allowlist останавливают миграцию (значения не переписываются); CHECK `ck_estimates_currency_allowed` (заменяет `ck_estimates_currency_format`), `ck_estimates_tax_rate_range`, `ck_estimates_tax_consistency`.
- EF-конфигурация обновлена; `dotnet ef migrations has-pending-model-changes` — No changes.

### 1.3. Сервис и API

- `POST /api/v1/work-orders/{id}/estimates` — опциональное тело `CreateEstimateDraftRequest { Currency?, TaxRate?, ValidUntil? }` (без тела — EUR, 0, null); валидация 400 при недопустимых значениях.
- `PUT /api/v1/estimates/{id}/terms` (`SetEstimateTermsRequest { TaxRate, ValidUntil? }`, Administrator/Dispatcher/Technician + `EnsureTechnicianMayActOn`): только `DRAFT` и заказ в `Diagnosis`/`AwaitingApproval`; после submit — 409; валюта не меняется; аудит `estimate.terms.updated`.
- `EstimateDto` + `taxRate`, `taxAmount`, `totalWithTax`, `validUntil`; события `EstimateDraftCreated`/`EstimateSubmitted`/`EstimateApproved` включают налоговые поля и `validUntil`; аудит submit/approve расширен.
- `WorkOrder.ApplyApprovedEstimate` получает `laborTotal`/`partsTotal`/`extraTotal` без налога (`total`), `totalWithTax` в заказ не переносится (в v1 без конвертации валют).
- Исправлена персистентность итогов: `PersistEstimateTotalsAsync` (SQL `UPDATE estimates` после add/remove item и `SetEstimateTerms`) — ранее при добавлении позиции EF не сохранял пересчитанные итоги в загруженную строку в той же транзакции; теперь `labor_total/parts_total/extra_total/total/tax_*` всегда совпадают с БД-проверками.

### 1.4. Документация

- `docs/m3/decisions/g9-estimate-rules-decision-rev1.md`, `docs/er-diagram.md` rev 5.2.4 §4.4.3, `docs/m2/domain-model.md` (EST-09/EST-12/EST-13), `docs/api.md`, `docs/database.md`, `README.md`/`README.ru.md`, `docs/m3/implementation-roadmap.md` (состояние на r79), `docs/m3/gates-status-2026-12-17-r77.md` §6.

## 2. Тесты и проверки r79

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (24 миграции) |
| Unit (`ServiceFlow.UnitTests`) | **78/78 passed** (r78: 74; +4: налог, заморозка после submit, `valid_until`, `ESTIMATE_EXPIRED`, allowlist/дефолт EUR) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **287/287 passed** (r78: 284; +3) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 204 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |
| Python / frontend | не перепроверялись (код не менялся) |

Новые интеграционные тесты (`EstimateG9IntegrationTests`, 3): полный поток дефолтов EUR/налог 0, явные `currency/taxRate/validUntil` (USD + 19%), валидация 400 (CHF, RUBLE, −1, 100.01, прошлое, +400 дней), `PUT terms` (7% → 23.33/356.66, null `validUntil`, 400, 403 customer, 404, 409 после submit), approve и запись в БД, EST-11; истёкшая версия — `409 ESTIMATE_EXPIRED` на approve и reject, новая версия v2 утверждается, заказ получает 100 без налога; DB CHECK — 23514 для валюты вне списка, `tax_rate` > 100, несогласованных `tax_amount`/`total_with_tax` и принятие согласованной строки. `PostgreSqlMigrationTests` дополнен проверкой колонок/CHECK G9 и списка 24 миграций. Обновлены существующие тесты: дефолт `EUR` вместо `RUB`, raw-вставки `estimates` с новыми колонками.

## 3. Инварианты

- Шесть принятых G5-документов не изменялись. G8, G4, G6a, G6b, G7b, G10, G11, G12b, G13 не закрыты. Миграции на непустую БД не применялись; Git/CI/Production не затрагивались.

## 4. Остаётся

- S6/S7 (G4/G6a), S5.4 (G8), S8 (G7b/G10/G11/G13), S9, S10 (G6b/G12b), P0–P4, Release v1.0.0. Формальное принятие r79 — отдельно.
