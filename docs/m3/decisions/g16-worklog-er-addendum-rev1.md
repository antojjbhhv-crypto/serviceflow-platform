# G16 WorkLog — узкий ER baseline addendum (rev 1)

- **Статус:** Accepted (в составе ревизии r76; подтверждение владельца по трактовке G16 от 2026-12-17)
- **Gate:** G16 — `WorkLog.minutes` nullability и правила закрытия (S0 Decision Register §3)
- **Область:** только таблица `WORK_LOGS` в `docs/er-diagram.md` (§3 ER-блок и §4.4, добавлен §4.4.1). Не изменяет ADR, M2, другие таблицы, а также G8/D-08, G15 и G9.
- **Миграция:** `20261217163513_S52WorkLogPersistence` (миграция 22, S5.2)
- **Реализация:** `ServiceFlow.Domain.Operations.WorkLog`, `OperationsService.StartWorkLogAsync` / `StopWorkLogAsync`, маршруты `/api/v1/work-orders/{id}/work-logs/start|stop`.

## 1. Причина

`docs/er-diagram.md` (rev 5.2.1) перечисляет поля `WORK_LOGS` без явной nullable-разметки, а CHECK в §4.4 описывает только закрытую запись. Принятое решение G16 требует зафиксировать поведение открытой записи: `StartWorkLog` создаёт запись с `ended_at = NULL` и `minutes = NULL`, `StopWorkLog` фиксирует `ended_at` и вычисляет `minutes`.

## 2. Уточнение ER

Блок `WORK_LOGS` (ER §3):

```text
WORK_LOGS {
    uuid id PK
    uuid work_order_id FK
    uuid technician_id FK
    timestamptz started_at NOT NULL
    timestamptz ended_at NULL
    integer minutes NULL
    text comment
}
```

| Состояние | `started_at` | `ended_at` | `minutes` |
| --- | --- | --- | --- |
| открытая запись (`StartWorkLog`) | `NOT NULL`, текущее UTC-время | `NULL` | `NULL` |
| закрытая запись (`StopWorkLog`) | без изменений | текущее UTC-время, `>= started_at` | `floor((ended_at - started_at) / 60s)` |

Проверки БД (ER §4.4 и §4.4.1):

- `started_at NOT NULL`;
- `ck_work_logs_state`: `(ended_at IS NULL AND minutes IS NULL) OR (ended_at >= started_at AND minutes = floor(extract(epoch FROM (ended_at - started_at)) / 60))`;
- `ck_work_logs_minutes_non_negative`: `minutes IS NULL OR minutes >= 0`;
- FK `work_order_id → work_orders(id)`, `technician_id → users(id)` — `RESTRICT`.

## 3. Доменные и прикладные правила (S5.2)

1. `WorkLog` — дочерняя сущность `WorkOrder` (WL-01, WL-06), не самостоятельный агрегат.
2. `StartWorkLog` допустим для заказа в `IN_PROGRESS` или `REWORK`, у которого назначен техник; запись создаётся для назначенного техника, действует только назначенный техник (G15-X11).
3. Повторный `StartWorkLog` при уже открытой записи этого техника по заказу запрещён (409); конкурентные запуски сериализуются блокировкой корня `WorkOrder` `FOR UPDATE`.
4. `StopWorkLog` закрывает открытую запись этого техника по заказу; `ended_at` — текущее UTC-время, `minutes` рассчитывается сервером; ручной ввод и редактирование `minutes` запрещены; повторная остановка/отсутствие открытой записи — 404.
5. Запись не переносится между заказами; самостоятельное согласование не вводится (WL-02, WL-06).
6. Пересечения интервалов в S5.2 не проверяются — это открытое решение G8/D-08.
7. Изменение WorkLog выполняется после блокировки корня `WorkOrder` `FOR UPDATE` (M2 §12.4).

## 4. Что не меняется

- ER §4.2 (partial unique) и другие §; M2, ADR, S0 Decision Register; G8/D-08, G15, G9; схема других таблиц.
- Существующие статусы `WorkOrder`, `ServiceRequest` и пары статусов.
