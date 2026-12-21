# ServiceFlow r72 — S4.7 backend demo scenario (script, verified against a disposable API run)

- **Ревизия:** r72 (review candidate), 2026-12-17
- **База:** r71 (`A:\serviceflow-platform-v0.1-r71-2026-12-17.zip`)
- **Основание:** продолжение S4 по указанию владельца (S4.7 «Демо-сценарий до согласованной сметы»); M2 §11.8 сценарий B.
- **Статус:** кандидат на ревью; **не v1.0.0**; S4 формально не закрыт; G9 (D-09) остаётся открытым.

## 1. Что добавлено

### 1.1. `scripts/s4-demo-scenario.py` (stdlib, публичный HTTP API)

Сценарий: Administrator входит → G5-идемпотентно создаёт категорию/модель/клиента/оборудование (те же ключи, что `s25-demo-data.py`, поэтому данные S2.5 переиспользуются) → находит/создаёт деталь `DEMO-PART-0001` → создаёт заявку → triage → берёт существующего Technician (`GET /api/v1/technicians`) → создаёт заказ → `diagnosis/start` → черновик и финализация протокола диагностики → смета v1 (`Labor 1 × 1000.005`, `Part 2 × 333.333`) → submit (`PendingApproval`) → `diagnosis/complete` (заказ `AwaitingApproval`) → отклонение версии v1 клиентом → смета v2 (`Labor 1 × 500`, `Part 1 × 200`) → submit → approve → проверка: заказ `Approved`, заявка `Accepted`, `laborCost=500`, `partsCost=200`, `totalCost=700`. Повторный запуск воспроизводит G5-ответы (replayed) и останавливается на уже выполненной заявке (`409` → сообщение).

### 1.2. Фактический прогон против реального API

- Одноразовая БД `sf_demo` (PostgreSQL 18.1), API запущен из `bin/Release/net10.0/ServiceFlow.Api.dll` с `Database__AutoMigrate=true` только для этой БД; после прогона процесс остановлен, `sf_demo` удалена (проверено: `serviceflow*`/`sf_demo` = 0).
- Техник для сценария вставляется в одноразовую БД (пароль/роль не нужны для staff-операций под Administrator; пользователь получает `user_roles TECHNICIAN`). В целевой среде нужен существующий Technician; об этом сказано в `docs/api.md` и README.
- Первый прогон (без техника) остановился с явной ошибкой скрипта; после добавления техника сценарий прошёл полностью, вывод зафиксирован (см. лог в Evidence-файле ниже).
- Повторный прогон: `Request already triaged`, exit code 0.
- Замечание: API в этой среде требует явных `ConnectionStrings__ServiceFlow`, `Authentication__Seed*`, `Branches__Seed*` (переменные окружения); в документации не менялось.

### 1.3. Документация

- `docs/api.md` — раздел «Demo scenario (S4.7)».
- `README.md` / `README.ru.md` — отметка S4.7.

## 2. Проверки r72

| Проверка | Результат |
| --- | --- |
| `python -m py_compile scripts/s4-demo-scenario.py` | OK |
| Прогон сценария против API + PostgreSQL 18.1 (`sf_demo`) | **успешно**: `Approved`, `Accepted`, `totalCost=700`, `estimateDecision=Approved` |
| Повторный прогон (идемпотентность G5) | `Request already triaged`, exit 0 |
| `serviceflow*`/`sf_demo` после прогона | 0 |
| .NET build/unit/integration | не изменялись в r72 (код C# не менялся; r71: build 0/0, unit 57/57, integration 269/269) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись; миграций 19; Git/CI/Production не затрагивались.
- Временные артефакты прогона (`sf_demo-tech.sql`, лог API `api-r72.log`) не входят в архив; `sf_demo` удалена.

## 4. Остаётся

- Решение G9 (D-09: налоги, `valid_until`, перечень валют, пересогласование); S4.7 API E2E-тест в кодовой базе (Playwright — S9/E2E, CI) не выполнялся.
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a); S7: durable outbox/1C-компенсация.
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
