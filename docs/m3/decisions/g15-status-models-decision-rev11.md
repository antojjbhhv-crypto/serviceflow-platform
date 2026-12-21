# G15 — модели статусов Customer / Asset / RepairTask (rev 11)

- **Статус:** Proposed, rev 11
- **Дата:** 2026-12-12
- **Gate:** G15
- **Блокирует:** S2, S5.3
- **Основа:** `g15-status-models-decision-rev10.md` (rev 10); rev 1–10 сохранены как история. S0 Decision Register §3 (G15), §4–§5; S0 Exit Protocol §2–§3; M2 Domain Model rev 1.4 §1, §10.3, §10.7, §10.11, §11.2–§11.3, §11.5–§11.6, §12.1–§12.4, §12.11; ER rev 5.1 §3–§4; ADR-0001 §2.11; Roadmap rev 0.4 §2, §4–§5
- **Решение:** не принято; rev 11 подготовлен на рассмотрение
- **Границы:** только проектирование. Код, ER, ADR, M2, Master Plan, Roadmap, миграции, GitHub Issues и Git не изменяются

## 0. Что изменено в rev 11

Rev 11 сохраняет Вариант B, перечни статусов, архивирование, порядок `REWORK`, классификацию блокировок rev10 и границы G15. Внесено уточнение по замечанию к rev 10:

1. В строке §5.5.1 `ServiceRequest + WorkOrder + Parts` список команд дополнен недостающей командой `MarkWaitingForParts`: композиция `MarkWorkOrderWaitingForAdditionalParts + MarkWaitingForParts + RequestPartReservation` приведена в полное соответствие с M2 §12.2.
2. В §8 добавлен явный интеграционный тест сценария дополнительных запчастей: совместное изменение `WorkOrder`, `ServiceRequest` и реального `PartReservation`, порядок `ServiceRequest → WorkOrder → PartReservation` и общий rollback.

Rev 10 (история): убрано широкое правило «любая операция с Parts добавляет ServiceRequest», зафиксированы два варианта порядка `WorkOrder → PartReservation` и `ServiceRequest → WorkOrder → PartReservation`; добавлена группа `WorkOrder + Parts`; добавлен тест двухагрегатного сценария без участия `ServiceRequest`.

## 0.1. Краткое решение

Предлагается доменная модель, в которой **бизнес-статус и архивный признак разделены**:

- `Customer.status`: `ACTIVE`, `INACTIVE`.
- `Asset.status`: `ACTIVE`, `OUT_OF_SERVICE`, `RETIRED`.
- `RepairTask.status`: `PLANNED`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED`.
- `archived_at`/`archived_by`/`archive_reason` — отдельный признак хранения, а не статус. Значения `ARCHIVED` в перечисленных статусах нет.
- `IN_REPAIR` для оборудования не вводится: состояние ремонта выводится из активного `WorkOrder`, а не дублируется в `Asset.status`.
- `BLOCKED` для клиента не вводится: блокировка учётной записи относится к Authentication, а не к бизнес-статусу клиента.

Статусы меняются только доменными командами. Причины деактивации, вывода из эксплуатации и отмены фиксируются в `audit_logs`; для архивирования используется существующее поле `archive_reason`.

## 1. Контекст и границы

ER содержит поля `status` у `customers`, `assets` и `repair_tasks`, но не задаёт перечень значений. M2 фиксирует это как открытый вопрос: для `Customer` и `Asset` значения должны быть определены в итерации 3, для `RepairTask` — после G15. S2 создаёт клиентов и оборудование, S5.3 добавляет команды и жизненный цикл работ. Без G15 нельзя определить перечень статусов API, допустимые переходы, роли и поведение при архивных записях.

G15 не переопределяет:

- жизненный цикл `ServiceRequest` и `WorkOrder` (ER §6.1–6.4, M2 §11);
- статусы контактов, учётных записей, смет, назначений и резервов;
- правила RBAC уровня G7b и доступ клиента к порталу D-05;
- архитектуру хранения, транзакционные границы G1 и идемпотентность G5.

Документ является входом для последующей ER-ревизии, если для выбранной модели потребуются `CHECK`-ограничения. Сам ER не изменяется.

## 2. Связь с baseline

| Источник | Что определяет |
| --- | --- |
| S0 Decision Register §3 (G15) | Нужно утвердить перечень значений и матрицу переходов, роли, причины, мягкую деактивацию/архивирование и влияние на связи; S2 и S5.3 заблокированы |
| S0 Decision Register §4–§5 | G15 остаётся отложенным; baseline amendments готовятся отдельно |
| S0 Exit Protocol §2–§3 | G15 не закрыт; S2 и S5.3 остаются заблокированными |
| Roadmap rev0.4 §2, §4–§5 | G15 нужен для конечного автомата и API; по Roadmap S2 зависит от G3/G5/G7a/G15 (G5 принят, G7a закрыт), S5 — от G8/G15/G16 |
| M2 §1.6 | Архивирование не меняет агрегатную принадлежность и бизнес-статус; `archived_at` — независимый признак хранения |
| M2 §10.3 | Customer: архив вместо удаления; контакт деактивируется через `status` |
| M2 §10.7 | Asset: архив вместо удаления; `status` обязателен, перечень — итерация 3 |
| M2 §10.11 | RepairTask: `status` обязателен; работа не имеет самостоятельного жизненного цикла вне заказа |
| M2 §11.1 | Статус меняется только доменной командой; прямой `PATCH` статуса запрещён |
| M2 §11.2–11.3 | `ArchiveCustomer`/`ArchiveAsset` уже существуют; отдельных команд деактивации Customer/Asset нет |
| M2 §11.6 | `AddRepairTask`/`UpdateRepairTask`; правила `RepairTask.status` не зафиксированы |
| M2 §12.11 | Перечень статусов `Customer`/`Asset`/`RepairTask` — открытый вопрос |
| M2 §12.3 | Матрица допустимых пар `ServiceRequest`/`WorkOrder`; `CreateWorkOrder` при `Customer.INACTIVE` обязан ей соответствовать |
| ER rev5.1 §3–§4 | `customers.status`, `assets.status`, `repair_tasks.status`; архивные поля Customer/Asset; отдельных полей причин статуса нет |
| ER rev5.1 `REPAIR_TASKS` | У `repair_tasks` нет `assigned_user_id`; назначение техника — `WORK_ORDERS.technician_id`; `WORK_LOGS.technician_id` относится к учёту времени. Draft-схема с полем задачи не является принятой ER |
| ADR-0001 §2.11 | Статусы и причины отмены/отказа; синхронизация заявки и заказа |
| G7b / D-05 | Полная матрица ролей и доступ клиента к порталу остаются открытыми; G15 задаёт только минимальные ограничения |

## 3. Термины

- **Бизнес-статус** — состояние доступности или выполнения, которое меняется доменной командой.
- **Деактивация** — перевод клиента в `INACTIVE`; запись остаётся видимой, новые заявки и оборудование блокируются, существующие заявки продолжаются.
- **Вывод из эксплуатации** — перевод оборудования в `RETIRED`; дальнейшая эксплуатация и новые заявки запрещены.
- **Архивирование** — установка `archived_at`; запись скрывается из активных выборок и становится доступной только для чтения, но не удаляется и не меняет бизнес-статус.
- **Терминальный статус** — состояние, из которого нет обычных переходов.
- **Дочерний жизненный цикл** — статус `RepairTask` в рамках `WorkOrder`; работа не является самостоятельным агрегатом.

## 4. Варианты решения

### Вариант A — единая модель с `ARCHIVED` и `IN_REPAIR`

`Customer`: `ACTIVE`, `INACTIVE`, `ARCHIVED`. `Asset`: `ACTIVE`, `IN_REPAIR`, `OUT_OF_SERVICE`, `RETIRED`, `ARCHIVED`. `RepairTask`: `OPEN`, `IN_PROGRESS`, `DONE`, `CANCELLED`.

**Плюсы:** статус сразу отвечает на вопрос «виден ли объект» и «ремонтируется ли он».

**Минусы:** `ARCHIVED` дублирует `archived_at` и противоречит M2 §1.6/GEN-06; `IN_REPAIR` дублирует статус `WorkOrder` и требует синхронизации; `OPEN`/`DONE` не отражают различие плановой и фактической работы. Модель создаёт два источника истины.

**Вывод:** не рекомендуется.

### Вариант B — доменные статусы, архив отдельно (рекомендуется)

`Customer`: `ACTIVE`, `INACTIVE`. `Asset`: `ACTIVE`, `OUT_OF_SERVICE`, `RETIRED`. `RepairTask`: `PLANNED`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED`. Архивирование — отдельный признак хранения.

**Плюсы:** сохраняет M2 §1.6; не дублирует `WorkOrder`; позволяет различать деактивацию, вывод из эксплуатации и архив; минимальный набор значений для API.

**Минусы:** для отображения «в ремонте» нужен запрос активного заказа; архив в v1 не имеет публичной команды восстановления; причины статусов хранятся в аудите, а не в отдельном поле.

**Вывод:** рекомендуется.

### Вариант C — только производные статусы

Не хранить `Asset.status` и `RepairTask.status`, а вычислять их из `WorkOrder`/`ServiceRequest`.

**Плюсы:** нет дублирования.

**Минусы:** ER уже содержит обязательные поля `status`; нельзя отличить `OUT_OF_SERVICE` от `RETIRED`, а `RepairTask` — отменённую работу от завершённой; потребуется ER-ревизия и усложнение запросов.

**Вывод:** не рекомендуется.

### Вариант D — бинарные статусы

`Customer`/`Asset`: `ACTIVE`/`INACTIVE`; `RepairTask`: `OPEN`/`CLOSED`; архив отдельно.

**Плюсы:** минимальная сложность.

**Минусы:** не выражает вывод оборудования из эксплуатации; `INACTIVE` смешивает временную деактивацию и окончательный вывод; `OPEN`/`CLOSED` не позволяют отличить выполненную работу от отменённой.

**Вывод:** не рекомендуется.

## 5. Рекомендация

Принять **Вариант B** со следующими правилами.

### 5.1. Общие принципы

1. Бизнес-статус и архивный признак независимы. Архивирование не добавляет статус `ARCHIVED` и не меняет текущий статус.
2. Статус меняется только командой; прямой `PATCH` статуса запрещён (M2 §11.1, GEN-04).
3. Терминальные статусы не имеют обычных обратных переходов.
4. Причины деактивации, вывода из эксплуатации и отмены обязательны и записываются в `audit_logs`; архивирование использует `archive_reason`.
5. Роли проверяются на сервере. Полная матрица G7b может уточнить минимальные права, но не отменяет запрет прямого изменения статуса.
6. Статус не удаляет и не каскадно не меняет связанные сущности. Заявки, заказы, работы и история сохраняются.
7. Команды `DeactivateCustomer`, `ReactivateCustomer`, `MarkAssetOutOfService`, `ReturnAssetToService`, `RetireAsset`, `StartRepairTask`, `CompleteRepairTask`, `CancelRepairTask` — проектное предложение для S2/S5.3; M2 не переписывается. Существующие `ArchiveCustomer`, `ArchiveAsset`, `AddRepairTask` и `UpdateRepairTask` сохраняются как команды; их предусловия уточняются отдельной M2-ревизией (п. 9).
8. `status` не может быть NULL: новый Customer/Asset создаётся в `ACTIVE`, новая RepairTask — в `PLANNED`.
9. G15 не переписывает M2. Изменения предусловий `ArchiveCustomer`/`ArchiveAsset`, ограничений `AddRepairTask`/`UpdateRepairTask` и новые команды статусов должны быть внесены отдельной принятой M2-ревизией; до неё G15 остаётся доменным решением. ER не меняется.
10. Значения статусов чувствительны к регистру и хранятся в верхнем регистре; API не нормализует произвольный регистр.

### 5.2. Customer

#### Значения

| Значение | Смысл | Новые заявки/оборудование | Существующие заявки |
| --- | --- | --- | --- |
| `ACTIVE` | Клиент обслуживается | Разрешены | Продолжаются |
| `INACTIVE` | Клиент деактивирован | Запрещены | Продолжаются |

`ARCHIVED` не является статусом. `BLOCKED` не является статусом Customer: блокировка логина — часть Authentication.

#### Переходы

| Из | Команда | В | Кто | Причина | Ограничения |
| --- | --- | --- | --- | --- | --- |
| `ACTIVE` | `DeactivateCustomer` | `INACTIVE` | Dispatcher, Administrator | Обязательна | Клиент не архивирован |
| `INACTIVE` | `ReactivateCustomer` | `ACTIVE` | Dispatcher, Administrator | Обязательна | Клиент не архивирован |

Других переходов нет. Повторная команда из того же состояния даёт `INVALID_STATE`; любая команда, меняющая архивную запись, — `IMMUTABLE`; `ArchiveCustomer` для уже архивной записи — `ALREADY_ARCHIVED`; нарушенное предусловие, не связанное с архивом, — `PRECONDITION`.

#### Деактивация и архив

- `INACTIVE` блокирует создание новых `ServiceRequest`, регистрацию новых `Asset`, выдачу новых `CustomerUserAccount` и повторное открытие `ReopenServiceRequest` для этого клиента. Запрет на `CustomerUserAccount` включает первичную привязку и повторную привязку уже существующего пользователя; существующие привязки не отзываются автоматически, их статус регулируется G7b/D-05. Существующие заявки, заказы и оборудование не отменяются и не архивируются; действия клиента по уже открытым заявкам (комментарии, согласование/отклонение сметы, отмена) сохраняются в пределах D-05/G7b.
- `CreateWorkOrder` для уже существующего `TRIAGED` `ServiceRequest` разрешён при `Customer.INACTIVE` только как составной use case `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`: деактивация не прерывает начатую обработку. Предусловия: заявка до операции в `TRIAGED`; активного `WorkOrder` нет; связанный `Asset` не `RETIRED`/архивный; назначаемый техник существует и доступен по филиалу заказа в соответствии с M2 §11.5; итоговая пара `ServiceRequest`/`WorkOrder` после commit допустима по M2 §12.3. `Customer.ACTIVE` для этой команды не требуется. Для архивного Customer создание заказа запрещено.
- `ArchiveCustomer` — отдельная команда. Предусловия: клиент существует, имеет статус `INACTIVE`, нет активных `ServiceRequest`/`WorkOrder` по определению §5.5, **каждый** связанный `Asset` имеет `status = 'RETIRED'`, есть `archive_reason`.
- Архивирование клиента **не оставляет активного оборудования**: выбран строгий вариант. `archived_at` у Asset не заменяет `RETIRED`: архивный Asset с `ACTIVE`/`OUT_OF_SERVICE` блокирует `ArchiveCustomer`. При наличии такого Asset сначала выполняется `RetireAsset`, при необходимости — `ArchiveAsset`. Иначе `ArchiveCustomer` возвращает `PRECONDITION`. Если архивный Asset уже имеет `ACTIVE`/`OUT_OF_SERVICE`, это нарушение инварианта; исправление — отдельная административная процедура вне G15.
- Обязательная последовательность: закрыть все `ServiceRequest` (`CLOSED`/`REJECTED`) и `WorkOrder` (`DELIVERED`/`CANCELLED`/`REJECTED`) → перевести каждый `Asset` в `RETIRED` → при необходимости `ArchiveAsset` → `ArchiveCustomer`. Для выполненных заказов используется `DELIVERED`, для отменённых/отклонённых — `CANCELLED`/`REJECTED`; активных заказов быть не должно.
- Архивная запись доступна только для чтения: нельзя менять профиль, контакты, статус, добавлять оборудование, заявки или учётные записи. История и связи сохраняются.
- Архивирование не каскадно: контакты, оборудование и заявки остаются; новые заявки по архивному клиенту запрещены. Оборудование должно иметь `RETIRED` (архивный признак — при необходимости) до архива клиента; заявки и заказы не меняют статус автоматически.
- В v1 архив односторонний: публичная команда восстановления не вводится. Если восстановление потребуется, это отдельное решение M2/API.

#### Семантика архива для связей

Общие правила для архива Customer и Asset:

- Архивом блокируются новые бизнес-операции с родителем и создание новых связей; сам агрегат и его дочерние записи становятся доступны только для чтения.
- История связанных агрегатов не удаляется и не скрывается. Просмотр профиля, контактов, оборудования, заявок и заказов остаётся доступен по RBAC; архив не создаёт новых прав доступа.
- Для архивного Customer контакты входят в агрегат и становятся доступны только для чтения; оборудование, заявки и заказы — отдельные агрегаты, они не архивируются каскадно и не меняют статус.
- Для архивного Asset дочерних записей нет; связанные заявки и заказы остаются историей и подчиняются своим правилам.
- Новые `Asset`, `ServiceRequest`, `CustomerUserAccount` для архивного Customer и новые `ServiceRequest`/`WorkOrder` для архивного Asset запрещены. `ReopenServiceRequest` для архивного Customer/Asset также запрещён: это новая активная операция, а не продолжение существующей.
- Изменение связанного агрегата, не входящего в архивный агрегат, регулируется его собственными правилами; если он сам архивирован, действует режим «только чтение». Предусловия архива гарантируют, что активных заявок и заказов у архивного родителя нет.

#### Роли и причины

- Деактивация/реактивация: Dispatcher или Administrator.
- Архивирование: Administrator.
- Причина деактивации/реактивации — свободный текст в `audit_logs.payload.reason`; причина архива — `archive_reason`.
- `CustomerContact.status` и статус учётной записи не входят в G15; деактивация клиента не меняет их автоматически.

### 5.3. Asset

#### Значения

| Значение | Смысл | Новые заявки | Существующие заявки |
| --- | --- | --- | --- |
| `ACTIVE` | Оборудование в эксплуатации | Разрешены | Продолжаются |
| `OUT_OF_SERVICE` | Временно не эксплуатируется | Разрешены, в том числе на ремонт | Продолжаются |
| `RETIRED` | Выведено из эксплуатации окончательно | Запрещены | Должны отсутствовать |

`ARCHIVED` не является статусом. `IN_REPAIR` не вводится: состояние ремонта определяется активным `WorkOrder`.

#### Переходы

| Из | Команда | В | Кто | Причина | Ограничения |
| --- | --- | --- | --- | --- | --- |
| `ACTIVE` | `MarkAssetOutOfService` | `OUT_OF_SERVICE` | Dispatcher, Administrator | Обязательна | Оборудование не архивировано |
| `OUT_OF_SERVICE` | `ReturnAssetToService` | `ACTIVE` | Dispatcher, Administrator | Обязательна | Оборудование не архивировано |
| `ACTIVE` | `RetireAsset` | `RETIRED` | Dispatcher, Administrator | Обязательна | Нет активных `ServiceRequest`/`WorkOrder` |
| `OUT_OF_SERVICE` | `RetireAsset` | `RETIRED` | Dispatcher, Administrator | Обязательна | Нет активных `ServiceRequest`/`WorkOrder` |

`RETIRED` терминален: обычных переходов обратно нет. Повторная команда из `RETIRED` даёт `TERMINAL_STATE`; любая команда, меняющая архивную запись, — `IMMUTABLE`; `ArchiveAsset` для уже архивной записи — `ALREADY_ARCHIVED`; нарушенное предусловие, не связанное с архивом, — `PRECONDITION`.

`OUT_OF_SERVICE` не блокирует создание новой заявки: именно в этом состоянии клиент может запросить восстановление. В ER нет отдельного признака «ремонт/обычное обслуживание», поэтому G15 не различает эти виды заявок; если бизнесу нужно разрешать только ремонт, потребуется отдельное поле/правило вне G15. Ограничение новых заявок даёт `RETIRED` или архив, а также статус клиента. Повторное открытие `ReopenServiceRequest` подчиняется тем же правилам: `OUT_OF_SERVICE` допускает, `RETIRED`/архив — нет.

#### Архив

- `ArchiveAsset` — отдельная команда. Предусловия: оборудование существует, имеет статус `RETIRED`, нет активных `ServiceRequest`/`WorkOrder` по определению §5.5, есть `archive_reason`. Последовательность: закрыть заказы → `RetireAsset` → `ArchiveAsset`; команда не меняет бизнес-статус.
- Семантика архива для связей — по общим правилам §5.2: история сохраняется, новые связи запрещены, связанные агрегаты не архивируются каскадно.
- Архивная запись доступна только для чтения: нельзя менять характеристики, статус, привязку к клиенту или создавать заявки. История сохраняется.
- Архивирование не каскадно: заявки, заказы, работы и записи времени сохраняются.
- В v1 архив односторонний; восстановление — отдельное решение.

#### Роли и причины

- `MarkAssetOutOfService`, `ReturnAssetToService`, `RetireAsset`: Dispatcher или Administrator; Technician не меняет статус оборудования в S2.
- `ArchiveAsset`: Administrator.
- Причины статусов — свободный текст в `audit_logs.payload.reason`; причина архива — `archive_reason`.

### 5.4. RepairTask

`RepairTask` — дочерняя сущность `WorkOrder`, а не самостоятельный агрегат. Её статус описывает выполнение конкретной работы, а не согласование, оплату или состояние заказа.

#### Значения

| Значение | Смысл |
| --- | --- |
| `PLANNED` | Работа добавлена и запланирована |
| `IN_PROGRESS` | Работа выполняется |
| `COMPLETED` | Работа завершена |
| `CANCELLED` | Работа отменена и не будет выполняться |

Для `RepairTask` не вводятся `BLOCKED` и статусы ожидания: `WAITING_PARTS` и `AWAITING_APPROVAL` относятся к `WorkOrder`/смете, а не к отдельной работе.

#### Переходы

| Из | Команда | В | Кто | Причина | Ограничения |
| --- | --- | --- | --- | --- | --- |
| — | `AddRepairTask` | `PLANNED` | Technician (назначенный), Dispatcher, Administrator | Не требуется | `WorkOrder` не в `QUALITY_CHECK`/`COMPLETED`/`DELIVERED`/`CANCELLED`/`REJECTED` |
| `PLANNED` | `StartRepairTask` | `IN_PROGRESS` | Technician (назначенный) | Не требуется | `WorkOrder` в `IN_PROGRESS` |
| `IN_PROGRESS` | `CompleteRepairTask` | `COMPLETED` | Technician (назначенный) | Не требуется | `WorkOrder` в `IN_PROGRESS` |
| `PLANNED` | `CancelRepairTask` | `CANCELLED` | Dispatcher, Manager, Administrator | Обязательна | `WorkOrder` не в `QUALITY_CHECK`/`COMPLETED`/`DELIVERED`/`CANCELLED`/`REJECTED` |
| `IN_PROGRESS` | `CancelRepairTask` | `CANCELLED` | Dispatcher, Manager, Administrator | Обязательна | То же |

В `WorkOrder.REWORK` разрешены добавление, обновление и отмена `RepairTask`; `StartRepairTask` и `CompleteRepairTask` выполняются только после `StartRework`, который переводит заказ в `IN_PROGRESS`. Попытка начать/завершить работу при `WorkOrder.REWORK` даёт `INVALID_STATE`; сначала выполняется `StartRework`.

`RepairTask.COMPLETED` и `RepairTask.CANCELLED` терминальны. Прямой переход `PLANNED → COMPLETED` не разрешается: начало работы фиксируется отдельно. `UpdateRepairTask` допускается только в `PLANNED` и при `WorkOrder` не в `QUALITY_CHECK`/`COMPLETED`/`DELIVERED`/`CANCELLED`/`REJECTED`: после `StartRepairTask` описание и `planned_hours` не редактируются. Исправление состава работ оформляется через `CancelRepairTask` и новую работу; фактические трудозатраты ведутся через `WorkLog`/`actual_hours` по S5.2/G16, а не через `UpdateRepairTask`.

#### Связь с WorkOrder

- `AddRepairTask` создаёт работу в `PLANNED`; `UpdateRepairTask` не меняет статус.
- `WorkOrder` не может перейти в `QUALITY_CHECK`, `COMPLETED` или `DELIVERED`, пока есть `RepairTask` в `PLANNED`/`IN_PROGRESS`.
- `DeliverWorkOrder` (`COMPLETED` → `DELIVERED`) при открытой работе отклоняется; автоматическая отмена `RepairTask` для `DELIVERED` не выполняется — работы должны быть завершены или отменены до `COMPLETED`.
- При `WorkOrder` → `CANCELLED`/`REJECTED` открытые работы переводятся в `CANCELLED` системной командой с причиной `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED` **в той же транзакции**, что и смена статуса заказа; завершённые работы сохраняются. Если транзакция откатывается, открытые работы остаются открытыми. Асинхронная отмена в v1 не допускается.
- При `WorkOrder` → `REWORK` завершённые работы не переоткрываются: для повторного ремонта создаются новые `RepairTask`.
- После `WorkOrder` `COMPLETED`/`DELIVERED`/`CANCELLED`/`REJECTED` новые работы не добавляются, существующие не меняются.
- `RepairTask.status` не влияет на статус заявки и не заменяет `WorkOrder.status`.

#### Назначение техника и авторизация

- В текущей ER rev5.1 у `REPAIR_TASKS` **нет** `assigned_user_id`; отдельные поля назначения есть у `WORK_ORDERS.technician_id` и `WORK_LOGS.technician_id`. Draft-схема с `RepairTask.assigned_user_id` не является принятой ER и не может быть основанием G15; расхождение Draft и ER rev5.1 должно быть устранено отдельной ER-ревизией до реализации.
- Единственное назначение, дающее Technician право выполнять работу, — `WorkOrder.technician_id`. Проверка: `work_orders.technician_id = actor_user_id` на момент команды.
- `RepairTask.assigned_user_id`, если он будет введён отдельной ER-ревизией, может быть только уточняющей ссылкой внутри назначения заказа: `NULL` или тот же пользователь, что `WorkOrder.technician_id`. Он не создаёт второго источника авторизации и не позволяет другому Technician выполнять работу. Назначение работы другому пользователю требует отдельного решения о нескольких техниках на заказе.
- Добавление/обновление: Technician, назначенный на заказ, Dispatcher или Administrator. Старт/завершение: только Technician, назначенный на заказ. Отмена: Dispatcher, Manager или Administrator.
- `AssignTechnician` выполняется Dispatcher только внутри composite `CreateWorkOrder → AssignTechnician → AcceptServiceRequest` и требует, чтобы техник существовал и был доступен по филиалу заказа (M2 §11.5, §12.2); standalone-сценарий не допускается. G15 это правило не меняет.
- Снятие или смена техника заказа не меняет `RepairTask.status`; новый назначенный техник может продолжить работу в `PLANNED`/`IN_PROGRESS`, прежний теряет право на действия. Если техник не назначен, команда возвращает `FORBIDDEN`/`PRECONDITION`.
- Причина отмены — свободный текст в `audit_logs.payload.reason`; отдельного поля в ER нет.
- `actual_hours` не является условием смены статуса; учёт времени и `WorkLog` остаются S5.2/G16.

### 5.5. Сводные инварианты связей

| ID | Инвариант | Проверка |
| --- | --- | --- |
| G15-X1 | Новый `ServiceRequest` создаётся только для `Customer.ACTIVE` и `Asset` в `ACTIVE`/`OUT_OF_SERVICE`, не архивного | App + Domain |
| G15-X2 | Новый `Asset` регистрируется только для `Customer.ACTIVE`; архивный клиент не получает новое оборудование | App |
| G15-X3 | `Customer.INACTIVE` не отменяет существующие заявки и заказы; блокируются новые заявки/оборудование/учётные записи, а действия по существующим заявкам регулируются D-05 | App |
| G15-X4 | `Asset.OUT_OF_SERVICE` не блокирует новую заявку; `RETIRED` и архив блокируют новые заявки | App |
| G15-X5 | `ArchiveCustomer`: `INACTIVE`, нет активных `ServiceRequest`/`WorkOrder`, **каждый** связанный `Asset` имеет `status='RETIRED'`; `archived_at` не заменяет `RETIRED`. `ArchiveAsset`: `RETIRED`, нет активных `ServiceRequest`/`WorkOrder` | App |
| G15-X6 | После `COMPLETED` новые `RepairTask` запрещены, существующие не изменяются. После `DELIVERED`/`CANCELLED`/`REJECTED` изменение `RepairTask` запрещено. При `CANCELLED`/`REJECTED` открытые работы переводятся в `CANCELLED` в той же транзакции | Domain + App |
| G15-X7 | `WorkOrder` не переходит в `QUALITY_CHECK`, `COMPLETED` или `DELIVERED` с открытыми `RepairTask`; для `CANCELLED`/`REJECTED` работы отменяются системно, для `DELIVERED` автоматической отмены нет | App |
| G15-X8 | Архив не каскадирует и не меняет бизнес-статус связанных сущностей | Domain |
| G15-X9 | `ReopenServiceRequest` считается новой активной операцией: разрешён только при `Customer.ACTIVE` и `Asset` в `ACTIVE`/`OUT_OF_SERVICE`, не архивном; `INACTIVE`/`RETIRED`/архив блокируют | App |
| G15-X10 | `CreateWorkOrder` для существующего `TRIAGED` `ServiceRequest` разрешён при `Customer.INACTIVE` только в use case `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`, при остальных предусловиях M2 (включая доступность техника по филиалу) и допустимой итоговой паре `ServiceRequest`/`WorkOrder` §12.3; запрещён при архивном Customer и `RETIRED`/архивном Asset | App |
| G15-X11 | Technician может выполнять действия только при `WorkOrder.technician_id = actor_user_id`; `RepairTask.assigned_user_id` в baseline отсутствует и не даёт прав | App + Domain |

Под «активным» `ServiceRequest` понимается статус, отличный от `CLOSED` и `REJECTED`. Под «активным» `WorkOrder` понимаются статусы `DRAFT`, `DIAGNOSIS`, `AWAITING_APPROVAL`, `APPROVED`, `WAITING_PARTS`, `SCHEDULED`, `IN_PROGRESS`, `QUALITY_CHECK`, `REWORK`, `COMPLETED`; `DELIVERED`, `CANCELLED` и `REJECTED` активными не являются (ER §4.2).

`COMPLETED` входит в активные, потому что до `DELIVERED` заказ ещё не выдан клиенту, удерживает частичный уникальный индекс активного заказа и допускает контролируемую отмену Manager. При этом `COMPLETED` не терминален: новые `RepairTask` в нём уже запрещены, а существующие не меняются. `DELIVERED`, `CANCELLED`, `REJECTED` — закрытые (терминальные) состояния; после них изменение `RepairTask` запрещено. Это определение применяется в §5.2–5.3, G15-X5 и во всех проверках G15; иных трактовок «активного»/«терминального» заказа в G15 нет.

### 5.5.1. Транзакционная граница межагрегатных инвариантов

G15-X1–X11 — обязательные инварианты, а не предварительные рекомендации. G1 задаёт транзакционную границу Application use case; M2 §12.4 задаёт базовые правила конкурентности: пессимистическую блокировку корня, фиксированный порядок `ServiceRequest → WorkOrder → PartReservation` и обязательную блокировку корня при изменении дочерних сущностей, включая `RepairTask → WorkOrder`. Эти правила обязательны и G15 их не заменяет. Инварианты обеспечиваются в одной транзакционной границе с защитой от конкурентных изменений; одной проверки Application до команды недостаточно.

| Группа | Команды | Обязательный эффект |
| --- | --- | --- |
| `WorkOrder` local | `AddRepairTask`, `UpdateRepairTask`, `StartRepairTask`, `CompleteRepairTask`, `CancelRepairTask`, `FinishRepair`, `FailQualityCheck`, `StartRework` | Сначала блокируется корень `WorkOrder`, затем при необходимости дочерняя `RepairTask`. Это внутриагрегатный порядок и не отменяет межагрегатный `ServiceRequest → WorkOrder → PartReservation`. |
| `ServiceRequest` + `WorkOrder` composite | `CreateWorkOrder`, `AssignTechnician`, `AcceptServiceRequest`, `PassQualityCheck`, `DeliverWorkOrder`, `DeclineRepair` | Сначала корень `ServiceRequest`, затем корень `WorkOrder`. `AssignTechnician` не коммитится standalone и выполняется только внутри composite. Проверка итоговой пары §12.3 и статуса SR — до commit. `CreateWorkOrder` дополнительно участвует в расширении Customer/Asset. |
| `WorkOrder` + `Parts` composite | `MarkWorkOrderWaitingForParts`/`RequestPartReservation`, `ScheduleAfterParts` | Сначала корень `WorkOrder`, затем `PartReservation`. `ServiceRequest` в этот use case не входит и не блокируется. |
| `ServiceRequest` + `WorkOrder` + `Parts` composite | `MarkWorkOrderWaitingForAdditionalParts` + `MarkWaitingForParts` + `RequestPartReservation`; `StartRepairAfterParts` + `MarkPartsReceived`; `CancelActiveWorkOrder` + `ReturnToTriage*`/`Close*` + `CancelPartReservation`/`ReleasePartReservation` (при участии резерва) | Сначала корень `ServiceRequest`, затем `WorkOrder`, затем `PartReservation`. Все изменения `ServiceRequest`, `WorkOrder`, `RepairTask` и резерва выполняются в одной транзакции; при rollback откатываются совместно. |
| Customer/Asset lifecycle | `ArchiveCustomer`, `ArchiveAsset`, `RegisterAsset`, `CreateServiceRequest`, `ReopenServiceRequest`, `DeactivateCustomer`, `ReactivateCustomer`, `MarkAssetOutOfService`, `RetireAsset`, `ReturnAssetToService` | Базовый порядок M2 §12.4 обязателен; для Customer/Asset используется совместимое расширение, согласованное до реализации. Проверка статуса/активных детей и commit архивной команды не могут разойтись с созданием, реактивацией или повторным открытием связи/заказа. Если `ReopenServiceRequest` создаёт новый заказ, он следует порядку `ServiceRequest → WorkOrder`. |

- В составном use case `CreateWorkOrder → AssignTechnician → AcceptServiceRequest` порядок захвата: корень `ServiceRequest` → корень `WorkOrder`. `PartReservation` в этом use case не участвует. Дочерняя `RepairTask` блокируется только после корня `WorkOrder`.
- `AssignTechnician` не существует как standalone-сценарий: команда выполняется только внутри composite `CreateWorkOrder → AssignTechnician → AcceptServiceRequest` (M2 §12.2).
- `PassQualityCheck`/`ResolveServiceRequest`, `DeliverWorkOrder`/`CloseServiceRequest`, `DeclineRepair`/`CloseAfterFinalRefusal` — composite `ServiceRequest` + `WorkOrder`: сначала корень `ServiceRequest`, затем `WorkOrder`.
- `CancelActiveWorkOrder` с `ReturnToTriage*`/`Close*` и отменой/освобождением резерва — composite `ServiceRequest` + `WorkOrder` + `PartReservation`: порядок `ServiceRequest → WorkOrder → PartReservation`. Все изменения `ServiceRequest`, `WorkOrder`, `RepairTask` и резерва выполняются в одной транзакции; при rollback откатываются совместно.
- Composite создания заказа дополнительно участвует в расширении Customer/Asset: проверки статуса Customer/Asset защищаются согласованным расширенным порядком; конкретная позиция Customer/Asset в расширении согласуется до кода и не заменяет базовый порядок M2.
- В use case, изменяющем только `WorkOrder` и его дочерние сущности, порядок: корень `WorkOrder` → при необходимости дочерняя `RepairTask`.
- Правило «корень `WorkOrder` раньше дочерней `RepairTask`» действует внутри агрегата и не отменяет межагрегатный порядок `ServiceRequest → WorkOrder → PartReservation`.
- `DeliverWorkOrder` (`COMPLETED` → `DELIVERED`) требует отсутствия `PLANNED`/`IN_PROGRESS` `RepairTask`. Если открытая работа есть, переход отклоняется с `PRECONDITION`; автоматическая отмена для `DELIVERED` не выполняется.
- Системная отмена открытых `RepairTask` выполняется только при `WorkOrder` → `CANCELLED`/`REJECTED`, в той же транзакции, что и смена статуса заказа. Иного механизма в v1 нет.
- `REWORK` в текущей модели M2 разрешён только из `QUALITY_CHECK`, то есть из активного состояния, и не открывает закрытый заказ повторно. Любой будущий переход из `DELIVERED`/`CANCELLED`/`REJECTED` в активное состояние обязан войти в ту же группу блокировок; без этого он не допускается.
- G15 задаёт обязательный результат — отсутствие активного ребёнка у архивного родителя и отсутствие открытой работы у `DELIVERED`/`CANCELLED`/`REJECTED`; базовый порядок M2 §12.4 сохраняется, а дополнительное расширение для Customer/Asset — отдельное условие реализации (5.5.2).
- Для конкурентных сценариев обязательны тесты из §8; успешная предварительная проверка без транзакционной защиты не считается выполнением инварианта.

### 5.5.2. Базовый и расширенный порядок блокировок

M2 §12.4 уже устанавливает обязательный базовый порядок: `SELECT ... FOR UPDATE` корня в начале use case, порядок `ServiceRequest → WorkOrder → PartReservation` и блокировку корня при изменении дочерних сущностей, включая `RepairTask → WorkOrder`. G15 не переопределяет и не отменяет эти правила.

Для composite `ServiceRequest` + `WorkOrder` (включая `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`, `PassQualityCheck`/`ResolveServiceRequest`, `DeliverWorkOrder`/`CloseServiceRequest`, `DeclineRepair`/`CloseAfterFinalRefusal`) порядок: корень `ServiceRequest` → корень `WorkOrder`. Для composite `ServiceRequest` + `WorkOrder` + `PartReservation` — `ServiceRequest → WorkOrder → PartReservation`. Для composite `WorkOrder` + `PartReservation` без `ServiceRequest` — `WorkOrder → PartReservation`. Для use case, изменяющего только `WorkOrder` и его дочерние сущности, — `WorkOrder` → при необходимости `RepairTask`.

Любая составная операция M2 §12.2 с участием Parts блокирует только участвующие агрегаты, сохраняя их относительный порядок по M2 §12.4:

- если участвуют `WorkOrder` и `PartReservation`: `WorkOrder → PartReservation`;
- если участвуют `ServiceRequest`, `WorkOrder` и `PartReservation`: `ServiceRequest → WorkOrder → PartReservation`.

Наличие `PartReservation` само по себе не требует блокировки `ServiceRequest`. Корень `ServiceRequest` блокируется только тогда, когда он входит в состав соответствующего use case. Все остальные composite M2 §12.2, затрагивающие `ServiceRequest` и `WorkOrder`, следуют порядку `ServiceRequest → WorkOrder`.

Для операций с Customer/Asset, которых нет в базовом порядке M2, до реализации должно быть подготовлено и согласовано совместимое расширение: все команды §5.5.1 обязаны соблюдать базовый порядок и дополнительную иерархию Customer/Asset. Composite создания заказа (`CreateWorkOrder → AssignTechnician → AcceptServiceRequest`) также участвует в этом расширении: проверки статуса Customer/Asset выполняются под защитой согласованного порядка, а не только базового M2. Конкретная дополнительная иерархия и SQL-механизм согласуются отдельно до кода; без этого G15-инварианты не считаются обеспеченными. Конкурентные тесты проверяют весь расширенный порядок, а не только базовые пары M2.

### 5.6. Минимальные роли

| Операция | Dispatcher | Administrator | Technician | Manager | Customer |
| --- | --- | --- | --- | --- | --- |
| Деактивация/реактивация Customer | да | да | нет | нет | нет |
| Архивирование Customer | нет | да | нет | нет | нет |
| `OUT_OF_SERVICE`/возврат Asset | да | да | нет | нет | нет |
| `RETIRED` Asset | да | да | нет | нет | нет |
| Архивирование Asset | нет | да | нет | нет | нет |
| Добавление/обновление RepairTask | да | да | да, если назначен | нет | нет |
| Старт/завершение RepairTask | нет | нет | да, если назначен | нет | нет |
| Отмена RepairTask | да | да | нет | да | нет |

Таблица задаёт минимальные ограничения S2/S5.3. Полная матрица G7b может расширить или уточнить права, но не должна разрешать прямой `PATCH` статуса. Для Technician «да, если назначен» означает проверку `work_orders.technician_id` на момент команды; `RepairTask.assigned_user_id` в baseline отсутствует и права не даёт. Смена техника не меняет статус задачи и не создаёт новый переход.

### 5.7. Причины и аудит

- Обязательная причина требуется для: `DeactivateCustomer`, `ReactivateCustomer`, `MarkAssetOutOfService`, `ReturnAssetToService`, `RetireAsset`, `CancelRepairTask`, `ArchiveCustomer`, `ArchiveAsset`.
- Каждый переход бизнес-статуса аудируется: `previous_status`, `new_status`, `actor_user_id`, `request_id`, `occurred_at`. Для `RepairTask` также `repair_task_id` и `work_order_id`. Это относится к `AddRepairTask` (создание в `PLANNED`), `StartRepairTask` и `CompleteRepairTask`, даже если причина для них не обязательна.
- `ArchiveCustomer`/`ArchiveAsset` и все статусные команды аудируются с фиксацией статуса до/после, исполнителя и `request_id`; для архива статус не меняется, причина хранится в `archive_reason`, для остальных команд — в `audit_logs.payload.reason`. Для переходов, где причина обязательна, она записывается вместе со статусами.
- Системная отмена `RepairTask` при отмене/отказе `WorkOrder` фиксируется отдельной записью аудита с системным кодом `WORK_ORDER_CANCELLED`/`WORK_ORDER_REJECTED`, исполнителем-системой и ссылкой на `work_order_id`; она не маскируется под действие Technician.
- Пользовательская причина — свободный текст: после `trim` непустой, от 1 до 1000 символов; строка из пробелов и превышение лимита дают `VALIDATION`. `archive_reason` подчиняется тому же лимиту на уровне API. Фиксированные коды причин для пользовательских действий в v1 не вводятся; системные коды — точные значения.
- Запись аудита выполняется в той же транзакции, что и изменение статуса (M2 §12.5); аудит append-only. Повторная статусная команда после потери ответа не создаёт второй записи аудита.

## 6. API, БД и ошибки

- API отдаёт статусы как строковые значения перечня; клиент не может записать произвольное значение.
- Прямой `PATCH /status` запрещён. Используются команды; недопустимый переход возвращает `INVALID_STATE`, переход из терминального состояния — `TERMINAL_STATE`, изменение архивной записи — `IMMUTABLE`, `ArchiveCustomer`/`ArchiveAsset` для уже архивной записи — `ALREADY_ARCHIVED`, нарушенное предусловие — `PRECONDITION`, конфликт связей — `CONFLICT`.
- HTTP-коды и формат ошибок определяются общим API-контрактом, а не G15.
- В ER поля остаются `text`. Доменный перечень значений и проверки приложения обязательны; `CHECK`-ограничения БД — отдельная ER-ревизия. До неё значения проверяются доменом и интеграционными тестами.
- `archived_at IS NOT NULL` означает архив; отдельного статуса `ARCHIVED` нет.
- Новые таблицы, колонки и миграции G15 не вводит.
- G5 (Idempotency-Key) не расширяется на статусные команды; автоматический replay ответа для них не выполняется.
- `AddRepairTask` — create-команда, а не статусная. G5 не расширяется на неё автоматически: повтор после потери HTTP-ответа может создать вторую `RepairTask`. G15 не вводит ключ идемпотентности и не гарантирует дедупликацию; до S5.3 требуется отдельное решение по идемпотентности создания.
- Повтор статусной команды после потери ответа: сервер возвращает `INVALID_STATE`/`TERMINAL_STATE` с доменными деталями `current_status`, `expected_target_status` и `allowed_commands`. Если `current_status == expected_target_status`, требуемое состояние уже достигнуто на момент проверки: клиент не повторяет переход. Это **не доказывает**, что именно предыдущий HTTP-запрос выполнил переход; клиент не должен трактовать совпадение как подтверждение результата конкретного запроса. Для `ArchiveCustomer`/`ArchiveAsset` `ALREADY_ARCHIVED` означает только, что запись уже архивна, и не является доказательством выполнения предыдущего запроса.
- Соответствие команд целевому статусу:

| Команда | `expected_target_status` |
| --- | --- |
| `DeactivateCustomer` | `INACTIVE` |
| `ReactivateCustomer` | `ACTIVE` |
| `MarkAssetOutOfService` | `OUT_OF_SERVICE` |
| `ReturnAssetToService` | `ACTIVE` |
| `RetireAsset` | `RETIRED` |
| `StartRepairTask` | `IN_PROGRESS` |
| `CompleteRepairTask` | `COMPLETED` |
| `CancelRepairTask` | `CANCELLED` |

- Повтор не делает команду успешной на сервере, не создаёт второго эффекта и второй записи аудита. Авторитетное состояние клиент получает через `GET` ресурса; формат тела ошибки определяется общим API-контрактом. Если требуется доказать результат конкретного HTTP-запроса, нужен идентификатор операции и сохранение её результата; это отдельное решение, не расширение G5 и не часть G15.

## 7. Последствия и риски

| Область | Последствие / риск | Смягчение |
| --- | --- | --- |
| Customer | Двух статусов может не хватить для будущих сценариев блокировки | `BLOCKED` не смешивать с Customer; при требовании — отдельное решение |
| Asset | Нет `IN_REPAIR`; UI должен запрашивать активный WorkOrder | Явный запрос/проекция; не дублировать статус заказа |
| Asset | `OUT_OF_SERVICE` не блокирует заявки | Это осознанно: заявка на восстановление должна создаваться; различия ремонта/обслуживания в G15 нет |
| Customer | Архив требует `RETIRED` у всего оборудования | Административная последовательность `RetireAsset` → при необходимости `ArchiveAsset` → `ArchiveCustomer`; явная ошибка `PRECONDITION` |
| RepairTask | Терминальность и запрет переоткрытия требуют новой работы при rework | История сохраняется; новые работы создаются в REWORK |
| RepairTask | Повтор `AddRepairTask` после потери ответа может создать дубликат | Отдельное решение по идемпотентности создания до S5.3; G15 не вводит ключ |
| Архив | Односторонний архив в v1 | Ошибочный архив — административная процедура; восстановление — отдельное решение |
| Связи | Проверки архивов и завершения WorkOrder на межагрегатном уровне | Транзакционная граница G1, блокировки, тесты S2/S5.3 |
| Блокировки | Базовый порядок M2 §12.4 есть; расширение для Customer/Asset ещё не определено | Сохранить M2 §12.4, согласовать расширение до реализации (5.5.2), конкурентные тесты |
| Повтор команд | После потери ответа нет replay G5 | `current_status` + `expected_target_status`; совпадение означает достигнутое состояние, не доказательство запроса; `GET` |
| RBAC | Минимальные роли могут быть расширены G7b | Серверная проверка; полная матрица отдельно |
| БД | Нет `CHECK` в ER | Доменная валидация и тесты; ER-ревизия отдельно |

## 8. Критерии принятия

G15 считается закрытым, когда:

1. Утверждены точные перечни значений: Customer — `ACTIVE`/`INACTIVE`; Asset — `ACTIVE`/`OUT_OF_SERVICE`/`RETIRED`; RepairTask — `PLANNED`/`IN_PROGRESS`/`COMPLETED`/`CANCELLED`.
2. Утверждены матрицы переходов, терминальные состояния и единое определение активных `ServiceRequest`/`WorkOrder`; недопустимые переходы дают `INVALID_STATE`/`TERMINAL_STATE`.
3. Утверждены минимальные роли и обязательные причины; причина проходит валидацию (1–1000 символов после `trim`) и пишется в аудит.
4. Подтверждено, что `ARCHIVED` не является статусом, а архивирование не меняет бизнес-статус; история и связи доступны только для чтения по RBAC, новые связи запрещены.
5. Подтверждены условия архива: Customer — `INACTIVE`, отсутствие активных заявок/заказов и `status='RETIRED'` у каждого связанного Asset (`archived_at` не заменяет `RETIRED`); Asset — `RETIRED` и отсутствие активных заявок/заказов.
6. Подтверждены связи: неактивный/архивный клиент блокирует новые заявки/оборудование; `RETIRED`/архивное оборудование блокирует новые заявки; `OUT_OF_SERVICE` не блокирует новую заявку (G15 не различает ремонт и обычное обслуживание); `ReopenServiceRequest` подчиняется тем же правилам и считается новой активной операцией; `CreateWorkOrder` для существующей `TRIAGED`-заявки разрешён при `INACTIVE` только в use case `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`, при остальных предусловиях M2 (включая доступность техника по филиалу) и допустимой итоговой паре §12.3, но запрещён при архиве/`RETIRED`.
7. Подтверждены правила RepairTask: нет прямого `PLANNED → COMPLETED`, нет переоткрытия; в `REWORK` разрешены добавление/обновление/отмена, но старт/завершение — только после `StartRework` → `IN_PROGRESS`; WorkOrder не переходит в `QUALITY_CHECK`/`COMPLETED`/`DELIVERED` с открытыми работами; после `COMPLETED` новые работы запрещены и существующие не изменяются; при `CANCELLED`/`REJECTED` работы отменяются в той же транзакции; после `DELIVERED`/`CANCELLED`/`REJECTED` изменения запрещены, для `DELIVERED` автоматической отмены нет.
8. Подтверждено, что API не принимает произвольный статус и прямой `PATCH` запрещён; повтор статусной команды возвращает `current_status` и `expected_target_status`, а их совпадение означает только достигнутое состояние, но не доказывает результат предыдущего HTTP-запроса. Повтор не создаёт второго эффекта/аудита; доказательство результата конкретного запроса требует отдельного идентификатора операции.
9. Подготовлены тесты S2/S5.3:
   - деактивация клиента блокирует новую заявку, но не существующую;
   - архив клиента с активной заявкой или с `ACTIVE`/`OUT_OF_SERVICE` оборудованием отклоняется;
   - архив клиента с архивным Asset, у которого статус `ACTIVE`/`OUT_OF_SERVICE`, отклоняется;
   - архив оборудования с активной заявкой/заказом отклоняется;
   - архив клиента/оборудования с `WorkOrder` в `COMPLETED` (до `DELIVERED`) отклоняется;
   - последовательность «закрыть заказы → `RETIRED` → `ArchiveAsset` → `ArchiveCustomer`» проходит; архив клиента после `RETIRED` всех Asset успешен;
   - `OUT_OF_SERVICE` позволяет создать новую заявку; `RETIRED`/архив оборудования блокирует;
   - `RepairTask` нельзя начать/завершить вне `WorkOrder.IN_PROGRESS`; в `REWORK` разрешены добавление/обновление/отмена работы, но `StartRepairTask`/`CompleteRepairTask` — только после `StartRework`; `UpdateRepairTask` после старта запрещён; `WorkOrder` нельзя завершить, перевести в `QUALITY_CHECK` или `DELIVERED` с открытой работой;
   - после `WorkOrder.COMPLETED` нельзя добавлять, изменять, начинать, завершать или отменять `RepairTask`; после `DELIVERED`/`CANCELLED`/`REJECTED` изменения также запрещены;
   - конкурентные `AddRepairTask` и `FinishRepair`/`PassQualityCheck`/`DeclineRepair`/`CancelActiveWorkOrder`, `StartRepairTask`/`PassQualityCheck`, `CompleteRepairTask`/`FinishRepair`, `CancelRepairTask`/`CancelActiveWorkOrder` не оставляют открытую работу у закрытого заказа;
   - `AddRepairTask` одновременно с `DeliverWorkOrder` не допускает выдачу заказа с открытой работой;
   - `MarkAssetOutOfService` одновременно с `RetireAsset` сериализуется; терминальный `RETIRED` не обходится;
   - `DeactivateCustomer` одновременно с `ArchiveCustomer`: архив возможен только после успешной деактивации, активный клиент не архивируется;
   - `ReturnAssetToService` одновременно с `RetireAsset`: `RETIRED` не откатывается, активное оборудование не остаётся у архивного Asset;
   - `UpdateRepairTask` одновременно с `CancelActiveWorkOrder`: после отмены заказа работа не изменяется и не остаётся открытой;
   - `ReactivateCustomer` одновременно с `ArchiveCustomer` не даёт одновременно активного и архивного клиента;
   - `CreateWorkOrder` одновременно с `DeactivateCustomer` для ранее созданной `TRIAGED` заявки: в use case `CreateWorkOrder → AssignTechnician → AcceptServiceRequest` заказ разрешён и при `INACTIVE` только при остальных предусловиях M2 и допустимой итоговой паре §12.3; итоговое состояние согласовано;
   - `CreateWorkOrder` при `INACTIVE` с активным заказом, без `AssignTechnician`/`AcceptServiceRequest` или с недопустимой парой §12.3 отклоняется;
   - назначение техника, недоступного по филиалу заказа, отклоняется; доступный по филиалу техник проходит полный composite use case;
   - standalone `AssignTechnician` отклоняется; команда выполняется только внутри composite `CreateWorkOrder → AssignTechnician → AcceptServiceRequest`;
   - полный composite создания заказа проверяет порядок `ServiceRequest` → `WorkOrder`, отсутствие `PartReservation` в этом use case и допустимую итоговую пару после commit;
   - `PassQualityCheck`/`DeliverWorkOrder`/`DeclineRepair` проверяются как composite `ServiceRequest` + `WorkOrder` с порядком `ServiceRequest → WorkOrder`;
   - двухагрегатный сценарий `MarkWorkOrderWaitingForParts`/`ScheduleAfterParts` с реальным `PartReservation` проверяет порядок `WorkOrder → PartReservation` и отсутствие блокировки `ServiceRequest`;
   - отдельный интеграционный тест сценария дополнительных запчастей (`MarkWorkOrderWaitingForAdditionalParts` + `MarkWaitingForParts` + `RequestPartReservation`) с реальным `PartReservation` проверяет совместное изменение `WorkOrder`, `ServiceRequest` и резерва, порядок `ServiceRequest → WorkOrder → PartReservation` и общий rollback: при ошибке на любом шаге статусы заказа и заявки и созданный резерв откатываются совместно;
   - отдельный трёхагрегатный сценарий `CancelActiveWorkOrder` с реальным `PartReservation` проверяет порядок `ServiceRequest → WorkOrder → PartReservation`;
   - `CancelActiveWorkOrder` проверяет согласованное итоговое состояние `ServiceRequest`, `WorkOrder`, `RepairTask` и `PartReservation`; при ошибке/rollback изменения `ReturnToTriage*`/`Close*`, работ и резерва откатываются совместно;
   - `CreateWorkOrder` одновременно с `ArchiveAsset`/`ArchiveCustomer` не оставляет активный заказ у архивного родителя;
   - `REWORK` одновременно с архивированием связанного оборудования не оставляет активный заказ у архивного Asset;
   - `CreateServiceRequest` одновременно с `DeactivateCustomer` и с `RetireAsset` не создаёт заявку для недоступного клиента/оборудования;
   - `ReopenServiceRequest` одновременно с `ArchiveCustomer`/`ArchiveAsset`/`RetireAsset`/`DeactivateCustomer` не создаёт активную заявку у недоступного родителя;
   - конкурентные `RegisterAsset`/`CreateServiceRequest` и архивирование не оставляют активного ребёнка у архивного родителя;
   - системная отмена работ откатывается вместе со статусом WorkOrder;
   - `StartRepairTask`/`CompleteRepairTask` создают запись аудита; повтор команды не дублирует аудит и не трактуется как доказательство предыдущего запроса;
   - Technician без назначения на `WorkOrder` не может добавлять/изменять/начинать/завершать `RepairTask`; task-level `assigned_user_id`, если появится, не расширяет права вне `WorkOrder.technician_id`;
   - пробельная или слишком длинная причина отклоняется; смена техника не меняет статус задачи;
   - для каждой конкурентной пары проверяются обе возможные последовательности захвата и конечное состояние БД, а не только ответ API;
   - composite `ServiceRequest` + `WorkOrder` проверяют порядок `ServiceRequest → WorkOrder`; composite с реальным `PartReservation` — `ServiceRequest → WorkOrder → PartReservation`;
   - тесты подтверждают базовый порядок M2 §12.4 и согласованный расширенный порядок Customer/Asset.
10. Зафиксировано, что G15 не редактирует ER/ADR/M2/код/Git; необходимые ER-ограничения и уточнения M2 оформляются отдельными принятыми ревизиями, а S2/S5.3 не разблокируются автоматически.
11. Зафиксировано, что базовый порядок блокировок M2 §12.4 обязателен и сохраняется: для composite `ServiceRequest` + `WorkOrder` — `ServiceRequest → WorkOrder`; для composite `ServiceRequest` + `WorkOrder` + `PartReservation` — `ServiceRequest → WorkOrder → PartReservation`; для composite `WorkOrder` + `PartReservation` без `ServiceRequest` — `WorkOrder → PartReservation`; для локальных команд `WorkOrder` — корень `WorkOrder` → дочерняя `RepairTask`. В `CancelActiveWorkOrder` изменения `ServiceRequest`, `WorkOrder`, `RepairTask` и резерва фиксируются или откатываются совместно. Дополнительная иерархия для Customer/Asset не входит в G15 и должна быть согласована до реализации. Без неё G15-инварианты не считаются обеспеченными.
12. Зафиксировано, что идемпотентность `AddRepairTask` не входит в G15: до S5.3 требуется отдельное решение, иначе повтор после потери ответа может создать дубликат.
13. Зафиксировано, что в текущей ER rev5.1 авторизация Technician основана на `WorkOrder.technician_id`; `RepairTask.assigned_user_id` отсутствует и может быть введён только отдельной ER-ревизией без второго источника авторизации.

## 9. Открытые вопросы

1. Нужна ли в v1 обратимая команда восстановления из архива (`UnarchiveCustomer`/`UnarchiveAsset`)? Рекомендация: нет; отдельное решение M2/API.
2. Может ли Manager архивировать Customer/Asset или это остаётся только Administrator? Полная матрица — G7b.
3. Доступ Customer к порталу в `INACTIVE`/архиве: история только для чтения или полный запрет? Зависит от D-05.
4. Требуется ли `RepairTask.actual_hours` при `CompleteRepairTask`? Учёт времени — S5.2/G16.
5. Нужны ли `CHECK`-ограничения статусов в ER и когда готовить ER-ревизию?
6. Нужны ли фиксированные коды причин вместо свободного текста?
7. Нужен ли отдельный признак «ремонт/обслуживание», чтобы `OUT_OF_SERVICE` разрешал только ремонтные заявки? В G15 такого признака нет; это отдельное поле/правило.
8. Нужен ли идентификатор статусной операции и сохранение её результата, чтобы доказать выполнение конкретного HTTP-запроса? Это отдельное решение, не G5 и не G15.
9. Нужен ли `Idempotency-Key` или иной идентификатор операции для `AddRepairTask`, чтобы повтор после потери ответа не создавал дубликат? Требуется отдельное решение до S5.3.
10. Нужно ли вводить `RepairTask.assigned_user_id` как уточняющее поле? В текущей ER rev5.1 его нет; если вводить — отдельная ER-ревизия, не создающая второго источника авторизации вне `WorkOrder.technician_id`.

## 10. Что не входит в G15

- Статусы `CustomerContact`, `CustomerUserAccount`, `ServiceRequest`, `WorkOrder`, `Estimate`, `Appointment`, `PartReservation`.
- Правила G7b/D-05, полная RBAC-матрица и доступ к порталу.
- `IN_REPAIR`, `ARCHIVED`, `BLOCKED` как значения статусов.
- Новые поля ER, миграции, SQL, код, UI-подписи и локализация.
- Дополнительная иерархия блокировок для Customer/Asset и SQL-механизм её реализации; базовый порядок M2 §12.4 сохраняется и не пересматривается. Это отдельное условие реализации (5.5.2).
- Идентификатор статусной операции и хранение результата для доказательства выполнения конкретного HTTP-запроса.
- Идемпотентность `AddRepairTask`: `Idempotency-Key`/иной идентификатор операции и политика дедупликации создания.
- Введение `RepairTask.assigned_user_id` и модели нескольких техников на заказе; в текущей ER rev5.1 такого поля нет, авторизация идёт по `WorkOrder.technician_id`.
- Автоматическое разблокирование S2/S5.3. Для S2 остаются G3 и G15; G5 принят, G7a закрыт. Для S5.3 остаются G8, G15, G16 (G16 требует отдельной ER-ревизии) и отдельное решение/ gate по идемпотентности `AddRepairTask`; идентификатор gate согласуется отдельно.
