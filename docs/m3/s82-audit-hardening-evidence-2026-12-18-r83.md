# ServiceFlow r83 — S8.2 Audit hardening: request_id and append-only audit log

- **Ревизия:** r83 (review candidate), 2026-12-18
- **База:** r82 (`A:\serviceflow-platform-v0.1-r82-2026-12-17.zip`)
- **Основание:** продолжение плана владельца после r82: S8.2 «Audit: Append-only, `request_id`, покрытие команд» (roadmap rev 0.4, блок D). Не требует новых gates: G11 (retention аудита) остаётся открытым и не подменяется.
- **Статус:** кандидат на ревью; **не v1.0.0**. Миграций 26.

## 1. Что добавлено

### 1.1. `request_id` для каждой записи аудита

- `AuditLog.RequestId` (`src/ServiceFlow.Domain/Operations/OperationsEntities.cs`), EF-конфигурация: `audit_logs.request_id varchar(128) NOT NULL DEFAULT ''`.
- `OperationsService.AuditAsync` заполняет `RequestId` из `CurrentRequestId()` — `Activity.Current?.TraceId.ToString()` (32 hex, один и тот же для всех записей одного HTTP-запроса), fallback — новый 32-символьный идентификатор (`Guid.NewGuid().ToString("N")`). Тот же источник используется в `AuditStatusTransitionAsync` и `SerializeRepairTaskAuditDetails` (единый `request_id` в details JSON и в колонке).
- `AuditLogDto` получил `RequestId`; `GET /api/v1/audit` возвращает `requestId`.

### 1.2. Append-only защита на уровне БД

- Миграция `20261218032420_S82AuditHardening`:
  - `ALTER TABLE audit_logs ADD request_id varchar(128) NOT NULL DEFAULT ''`;
  - функция `prevent_audit_logs_mutation()` (`RAISE EXCEPTION 'audit_logs is append-only (S8.2)' USING ERRCODE = '55000'`);
  - триггер `trg_audit_logs_append_only` — `BEFORE UPDATE OR DELETE ON audit_logs FOR EACH ROW EXECUTE FUNCTION prevent_audit_logs_mutation()`.
  - `Down` удаляет триггер, функцию и колонку.
- Прежние способы записи (raw SQL `INSERT INTO audit_logs (...)` в тестах без перечисления `request_id`) работают благодаря `DEFAULT ''`.

### 1.3. Тесты

- Новый `tests/ServiceFlow.IntegrationTests/Operations/AuditHardeningIntegrationTests.cs` (`[PostgresFact]`): `customer.created` пишет `request_id` длиной 32; `GET /api/v1/audit` отдаёт тот же `requestId`; `UPDATE`/`DELETE` по `audit_logs` отклоняются SQLSTATE `55000`; строка не изменена.
- `PostgreSqlMigrationTests`: 26-я миграция в списке (после `20261217185000_S71ReworkReason`); проверка колонки `request_id` (`NOT NULL`, `character varying(128)`) и триггера `trg_audit_logs_append_only` (`NOT tgisinternal`).

## 2. Проверки r83

| Проверка | Результат |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 предупреждений / 0 ошибок |
| `dotnet ef migrations has-pending-model-changes` | No changes (26 миграций) |
| Unit (`ServiceFlow.UnitTests`) | **78/78 passed** (без изменений) |
| Integration с `SERVICEFLOW_CONNECTION` (PostgreSQL 18.1, 127.0.0.1:55432) | **296/296 passed** (r82: 295; +1 `AuditHardeningIntegrationTests`) |
| Integration без `SERVICEFLOW_CONNECTION` | 89 passed, 207 skipped, 0 failed |
| Временные БД `serviceflow_test_*` | удалены (0) |

## 3. Инварианты

- Шесть принятых G5-документов не изменялись; G5 `Idempotency-Key` не расширялся.
- Открытые gates не закрывались: G4/G6a (Proposed, r80), G8, G6b, G7b, G10, G11, G12b, G13. G11 остаётся открытым: будущая политика retention `audit_logs` должна явно учитывать триггер append-only (отдельная миграция/механизм).
- Миграции на непустую БД не применялись; Git/CI/Production не затрагивались.

## 4. Остаётся

- S8: S8.3 RBAC/филиалы (G7b), S8.5 вложения (G10), S8.6 retention (G11/G13).
- S6/S7.3 — после принятия G4/G6a (ответы владельца/1С на вопросы `g4-onec-http-contract-rev1.md`, r80).
- S5.4 (G8), S9 (frontend и PWA шести ролей), S10 (аналитика, Docker/CI/E2E, G6b/G12b), P0–P4, Release v1.0.0. Формальное принятие r83 — отдельно.
