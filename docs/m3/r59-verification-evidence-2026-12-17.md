# ServiceFlow r59 — подтверждение в среде .NET 10 + PostgreSQL 18.1 + Node/Vitest

- **Ревизия:** r59 (review candidate), проверка выполнена 2026-12-17
- **Источник:** `A:\serviceflow-platform-v0.1-r59-2026-12-17.zip`, 1 903 110 байт, SHA-256 `7f3ad92a491209fa06a0e1c77f95b9ad71c2807969ec118a6ef5357f1f7237c9`
- **Отчёт-основание:** `docs/m3/r59-review-hardening-2026-12-17.md`
- **Назначение:** выполнить в полноценной среде проверки, которые в среде автора r59 были недоступны (`.NET build`, unit/integration на PostgreSQL, `npm ci`/`npm run build`/`npm test`), и зафиксировать результат без ослабления ограничений.
- **Статус:** r59 — промежуточная техническая ревизия; **не v1.0.0**; формальные статусы этапов и отложенные gates не изменялись.

## 1. Целостность архива r59

| Проверка | Результат |
| --- | --- |
| Размер ZIP | 1 903 110 байт — совпадает с заявленным |
| SHA-256 ZIP | `7f3ad92a491209fa06a0e1c77f95b9ad71c2807969ec118a6ef5357f1f7237c9` — совпадает |
| Записи ZIP / строки manifest | 393 / 392 |
| `zipfile.testzip` | ошибок нет |
| SHA-256 manifest | `674bb1317ab52558f231c6e5fd57c178d68bf54aabb8b28d7e9332e5b753dd17` — совпадает с заявленным и встроенным |
| Расхождений хешей / отсутствующих / неучтённых | 0 / 0 / 0 |
| Шесть принятых G5-документов | 6/6 SHA-256 совпадают с baseline |

## 2. Изменения относительно r58

Manifest r59 против r58: **2 добавленных, 7 изменённых, 0 удалённых**.

- Добавлены: `docs/m3/r59-review-hardening-2026-12-17.md`, `frontend/src/api.test.ts`.
- Изменены: `README.md`, `README.ru.md`, `frontend/src/App.tsx`, `frontend/src/styles.css`, `src/ServiceFlow.Application/Operations/OperationsService.cs`, `src/ServiceFlow.Domain/Operations/OperationsEntities.cs`, `tests/ServiceFlow.IntegrationTests/Operations/PartsReservationSagaIntegrationTests.cs`, `tests/ServiceFlow.UnitTests/Operations/OperationsLifecycleTests.cs`.
- Миграции не добавлялись (13 миграций, как в r58); схема БД не менялась.

### 2.1. Позднее подтверждение резерва (дефект r58)

- Домен: `PartReservation.RecordLateExternalReservation(externalReservationId)` (только `Cancelled`; идемпотентно для того же id; другой id — `InvalidOperationException`), `PartReservation.MarkLateExternalReservationReleased()` (только `Cancelled` с непустым id; очищает `ExternalReservationId`, статус остаётся `Cancelled`).
- `ReservePartAsync`: при позднем подтверждении для `Cancelled`-резерва внешний id сохраняется в `external_reservation_id` в финальной транзакции до вызова освобождения; `CANCELLED` остаётся терминальным.
- `ReleaseReservationAsync`: `Cancelled` без `ExternalReservationId` — идемпотентный no-op; `Cancelled` с сохранённым `ExternalReservationId` — повторное освобождение через 1С; успех очищает id (`part.reservation.late_released`), ошибка оставляет id и пишет `part.reservation.late_release_failed`, статус остаётся `Cancelled`.
- `CompleteReservationReleaseAsync` и `RecordReservationReleaseFailureAsync` учитывают `Cancelled` с сохранённым внешним id.
- Новые тесты: unit `Late_external_release_handle_is_persisted_and_cleared_only_after_confirmation`; integration `Failed_late_release_keeps_external_id_and_can_be_retried_without_reopening_cancelled_status` (первый release падает → повтор проходит → `Cancelled` остаётся).

### 2.2. Frontend

- Убрана форма регистрации оборудования (`AssetForm`), которая отправляла заведомо заблокированный `POST /api/v1/assets`; вместо неё показывается уведомление о Gate R1.
- В таблице резервов добавлена колонка `Actions` с кнопкой `Release / retry` для `Reserved`, `PendingRelease`, `ReleaseFailed` и `Cancelled` с непустым `externalReservationId`.
- Добавлен `frontend/src/api.test.ts` — 3 Vitest-теста API-клиента (GET + cookie credentials; CSRF/idempotency-заголовки и повтор ключа после 503; ответ 204).

### 2.3. Документация

- `README.md` и `README.ru.md` описывают реализованный атомарный сценарий создания заказа/назначения техника/принятия заявки, повторяемую компенсацию позднего резерва и сохраняющиеся открытые решения/gates; статус — «v0.1, кандидат на техническую приёмку; не production-ready v1.0.0».

## 3. Проверки, выполненные в этой среде

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| Unit-тесты (`ServiceFlow.UnitTests`, Release) | **38/38 passed** (было 37; +1 unit r59) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, `127.0.0.1:55432`) | **243/243 passed** (было 242; +1 integration r59) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 160 skipped, 0 failed |
| Одноразовые БД `serviceflow_test_*` после прогонов | 0 |
| `npm run build` (`tsc --noEmit && vite build`) | успешно; `dist/assets/index-*.js` 239.16 kB, CSS 3.32 kB |
| `npm test` (`vitest run`) | **3/3 passed** (`src/api.test.ts`) |
| `analytics/tests/test_metrics.py` | 5 passed |
| `analytics/tests/test_consumer.py` | не выполняется в этой среде: `ModuleNotFoundError: No module named 'pika'` (зависимость не установлена; относится к существующему consumer-тесту, не к изменениям r59) |
| `onec-mock/tests` | 3 passed |

Примечание: `npm ci` в данной среде не переустанавливался — использован `node_modules`, уже установленный для r58 из того же `package-lock.json` (r59 `package.json`/`package-lock.json` не изменялись). `dist`/`node_modules` в архив не входят.

## 4. Инварианты

- Шесть принятых G5-документов не изменялись (6/6 SHA-256 совпадают).
- Gate R1 закрыт: `POST /api/v1/assets` по-прежнему отвечает `403 gate_r1_not_passed` (`OperationsEndpoints.cs` строки 240–247); `RegisterAsset` не реализован.
- Contact POST остаётся test-only; `CustomerContactAdded` не добавлялся.
- G7b не принят; CAT-03 вне v1.
- Миграций не добавлялось; схема БД не менялась.
- Git, CI, Production и внешние системы не затрагивались; оригинальный архив r59 не изменялся.

## 5. Статус и открытые вопросы

- r59 подтверждён фактическими прогонами в .NET 10 + PostgreSQL 18.1 + Node/Vitest; замечаний, требующих исправления в r59, прогоны не выявили.
- Проект остаётся промежуточной ревизией v0.1 и **не является v1.0.0**: по реестру S0 и Roadmap rev0.4 открыты gates G4 (реальный HTTP-контракт 1С), G14 (формат номеров), G7b (полная RBAC), G8, G9, G10, G11, G12b, G13, G15 (детали S2/S5); Gate R1 закрыт; этапы S3–S10 и P0–P4 не завершены.
- Следующие шаги требуют решений владельца по этим gates и/или отдельного открытия Gate R1; без них зависимые этапы не реализуются.
