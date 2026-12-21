# ServiceFlow r81 — S7.1: причина REWORK (локальная часть S7)

- **Ревизия:** r81 (review candidate), 2026-12-17
- **База:** r80 (`A:\serviceflow-platform-v0.1-r80-2026-12-17.zip`)
- **Основание:** решения владельца от 2026-12-17: (1) `FailQualityCheck` требует причину (REWORK_REASON_REQUIRED, 1..1000); (2) локальную часть S7 делать сейчас, durable-компенсацию через 1С (S7.3) — после G4; (3) проверка качества остаётся за Administrator/Dispatcher.
- **Статус:** кандидат на ревью; **не v1.0.0**; S7.3 и S6 заблокированы G4/G6a.

## 1. Что реализовано

- Домен `WorkOrder`: `FailQualityCheck(string reworkReason)` — пустая/пробельная причина → `ArgumentException` с `REWORK_REASON_REQUIRED` (400), длиннее 1000 → 400; причина сохраняется в `WorkOrder.ReworkReason` и остаётся после `Rework → InProgress → Completed → Delivered`. `WorkOrderDto.reworkReason`.
- Миграция `20261217185000_S71ReworkReason` (25-я): `work_orders.rework_reason text NOT NULL DEFAULT ''`; backfill `legacy_rework` для существующих `Rework` с пустой причиной; CHECK `ck_work_orders_rework_reason` — `status <> 'Rework' OR btrim(rework_reason) <> ''`.
- `POST /api/v1/work-orders/{id}/quality/fail` принимает `{ "reason": "…" }` (ранее тело отсутствовало); роль — Administrator/Dispatcher; аудит `workorder.quality.rework` с причиной; повтор вне `QualityCheck` → 409 и причина не меняется.
- ER rev 5.2.5 §4.4.4, M2 §11.6 (строка `FailQualityCheck`), `docs/api.md`, `docs/database.md`, `docs/m3/implementation-roadmap.md`, `docs/m3/gates-status-2026-12-17-r77.md` §8.

## 2. Проверки r81

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (25 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **78/78 passed** (обновлены вызовы `FailQualityCheck`; добавлены проверки пустой/длинной причины) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **288/288 passed** (r79: 287; +1 `ReworkReasonIntegrationTests`) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 205 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |
| Python / frontend | не перепроверялись (код не менялся) |

Тест `ReworkReasonIntegrationTests`: fail без тела/с пробельной/длинной причиной → 400 `REWORK_REASON_REQUIRED` и заказ остаётся `QualityCheck`; technician → 403; fail с причиной → 200, `status=Rework`, `reworkReason` в DTO, причина в `work_orders`, аудит `workorder.quality.rework`; повтор → 409 и причина не меняется; DB CHECK 23514 при `Rework` с пустой причиной; полный цикл `Rework → InProgress → Completed → Delivered` сохраняет причину. Обновлены 3 существующих теста, вызывавших `/quality/fail` без причины.

## 3. Инварианты

- Шесть принятых G5-документов не изменялись. G4/G6a — Proposed (r80); S6/S7.3 заблокированы. G8, G6b, G7b, G10, G11, G12b, G13 не закрыты. Миграции на непустую БД не применялись; Git/CI/Production не затрагивались.

## 4. Остаётся

- S7.3 (durable-компенсация резерва через 1С) и S6 — после принятия G4/G6a; S5.4 (G8); S8 (G7b/G10/G11/G13); S9; S10 (G6b/G12b); P0–P4; Release v1.0.0. Формальное принятие r81 — отдельно.
