# ServiceFlow r71 — S4.6 concurrency/rollback: transaction retry, pair matrix, approval race

- **Ревизия:** r71 (review candidate), 2026-12-17
- **База:** r70 (`A:\serviceflow-platform-v0.1-r70-2026-12-17.zip`)
- **Основание:** продолжение S4 по указанию владельца (S4.6: «Тесты rollback, FOR UPDATE, 40001/40P01»); M2 §12.3–§12.4.
- **Статус:** кандидат на ревью; **не v1.0.0**; S4 формально не закрыт; G9 (D-09) остаётся открытым.

## 1. Что добавлено

### 1.1. Повтор транзакции при transient-ошибках (M2 §12.4)

- `EfTransactionRunner` (`src/ServiceFlow.Infrastructure/Persistence/EfTransactionRunner.cs`): при `PostgresException` SQLSTATE `40001` (serialization_failure) или `40P01` (deadlock_detected), а также `DbUpdateConcurrencyException` (в цепочке исключений) повторяет **весь use case** в новой транзакции `READ COMMITTED` с очищенным `ChangeTracker` (агрегаты перезагружаются заново), максимум `MaxAttempts = 3` попытки. Прочие ошибки — откат и проброс, как раньше. В ambient-транзакции (G5) поведение не изменилось: без ретраев.
- Откат при transient-ошибке игнорирует повторный сбой rollback (транзакция уже абортирована); при не-transient ошибке `TransactionRollbackException` по-прежнему кладётся в `Data`.

### 1.2. Тесты

- Unit `tests/ServiceFlow.UnitTests/Operations/StatusPairMatrixTests.cs` (3 факта): полная матрица пар M2 §12.3 (9 статусов заявки × 13 статусов заказа × `started_at` false/true) через `OperationsService.IsStatusPairAllowed`; отдельные проверки зависимости `WAITING_PARTS` от `started_at`. Для этого добавлен публичный предикат `OperationsService.IsStatusPairAllowed` (обёртка над `EnsureStatusPairAllowed`).
- Integration `tests/ServiceFlow.IntegrationTests/Persistence/EfTransactionRunnerRetryTests.cs` (4 факта): 40001 → ретрай всего use case, ровно одна строка после commit, `attempts = 2`; 40P01 → то же; не-transient `23514` → без ретрая, откат; исчерпание попыток → 3 попытки и проброс 40001, данных нет.
- Integration `EstimateVersionedIntegrationTests.Concurrent_estimate_approvals_allow_exactly_one_winner`: два параллельных `POST /api/v1/estimates/{id}/approve` в разных сессиях → ровно один `200` и один `409`; заказ `Approved`, заявка `Accepted`, в БД одна утверждённая смета (FOR UPDATE + partial unique как последняя защита).

### 1.3. Документация

- `docs/database.md` — раздел «Transaction retry (M2 §12.4)».
- `README.md` / `README.ru.md` — отметка S4.6.

## 2. Проверки r71

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release --no-incremental` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (19 миграций; схема не менялась) |
| Unit (`ServiceFlow.UnitTests`) | **57/57 passed** (r70: 54; +3) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **269/269 passed** (r70: 264; +5) |
| Integration без `SERVICEFLOW_CONNECTION` | 83 passed, 186 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены |
| Python / frontend | не перепроверялись (код не менялся) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; открытые gates не менялись; миграций по-прежнему 19; Git/CI/Production не затрагивались.
- Прежние маршруты и поведение смет/диагностики не изменены; единственное новое API-пространство — `OperationsService.IsStatusPairAllowed` (чистый предикат для тестируемости матрицы).

## 4. Остаётся

- S4: демо-сценарий S4.7 (backend API), решение G9 (D-09).
- S5: Appointment/WorkLog/RepairTask (G8/G15/G16); S6: контракт 1С (G4/G6a); S7: durable outbox/1C-компенсация.
- S8: G7b, уведомления, G10, G11/G13; S9; S10 (G6b/G12b); P0–P4.
