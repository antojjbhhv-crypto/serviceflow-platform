# ServiceFlow — управление сервисным центром и жизненным циклом оборудования

Полноценный вертикальный срез сервисной платформы: клиенты, оборудование, заявки на ремонт, ремонтные заказы, диагностика и сметы, резервирование запчастей через 1С-совместимый API, аудит и аналитика.

> Статус: **v1.0.0, portfolio-release (2026-12-18; перепроверено 2026-12-21)**. Честная карта реализованного и ограничений: [ROADMAP.md](ROADMAP.md). Реализован полный вертикальный срез: клиенты, оборудование, заявки, ремонтные заказы, диагностика, сметы, планирование с буфером 30 мин, WorkLog, RepairTask, качество/REWORK, уведомления, вложения, аудит с маскированием ПДн и retention, RBAC, PWA, аналитика/CSV, CI и немецкий публичный сайт. Реальная конфигурация 1С пока не подключена — используется mock по контракту rev 1; проект не является production-сертифицированным продуктом.

## Стек

- **Backend:** C# / .NET 10, ASP.NET Core minimal API, EF Core, PostgreSQL 18, ASP.NET Core Identity (cookie + CSRF).
- **Frontend:** React 19 + TypeScript + Vite.
- **Аналитика:** Python 3.12 + FastAPI + psycopg.
- **Интеграция:** 1С-совместимый HTTP/JSON mock (FastAPI).
- **Инфраструктура:** Docker Compose, PostgreSQL 18, RabbitMQ, nginx.
- **Тесты:** xUnit, pytest, сборка frontend.

## Быстрый запуск

```bash
cp .env.example .env
# Сгенерируйте уникальные секреты для POSTGRES_PASSWORD, ADMIN_PASSWORD,
# ANALYTICS_API_KEY и RABBITMQ_PASSWORD (например: openssl rand -hex 32).
docker compose up -d postgres rabbitmq
# Применить схему явно к одноразовой локальной БД:
docker compose --profile migrate run --build --rm migrate
# Запустить API, UI и фоновые службы (API не применяет миграции при старте):
docker compose up -d --build
```

Адреса:

- UI: http://localhost:8088
- API: http://localhost:5080
- OpenAPI: http://localhost:5080/openapi/v1.json
- Аналитика: http://localhost:8081/analytics/v1/dashboard (заголовок `X-Analytics-Key`)
- RabbitMQ: http://localhost:15672 (учётные данные из `.env`)
- Mock 1С: http://localhost:8082/health

Демонстрационный вход (только для изолированной локальной БД):

```text
admin / значение из ADMIN_PASSWORD
```

API не применяет EF-миграции автоматически при старте. Изменения схемы запускаются только отдельной командой профиля `migrate` выше. Используйте её только для одноразовой локальной БД. Перед миграцией любой непустой БД обязателен аудит данных и проверенная восстанавливаемая резервная копия. Миграция `20261217175600_S71WorkOrderCancellationMetadata` намеренно останавливается, если в БД уже есть заказы со статусом `Cancelled`: нужно подтвердить инициатора, код причины, автора и время по истории аудита до миграции. Её Down удаляет сохранённые метаданные отмены. Это dev/demo профиль, не production deployment.

Демо-данные S2.5 (идемпотентный скрипт через API: категория, модель, клиент, оборудование): `python scripts/s25-demo-data.py`; переменные `SERVICEFLOW_URL` (по умолчанию `http://localhost:5080`), `SERVICEFLOW_USER`, `SERVICEFLOW_PASSWORD`. Повторный запуск возвращает сохранённые ответы G5 и не создаёт дублей.

## Реализованный основной сценарий

1. Войти администратором.
2. Создать клиента.
3. При необходимости создать оборудование через `POST /api/v1/assets` (роль Administrator/Dispatcher; привязка к активной модели каталога или без модели; проверки G3 и G5-идемпотентность) либо использовать уже зарегистрированный и неархивированный Asset.
4. Создать заявку и провести триаж.
5. Создать ремонтный заказ из заявки, одновременно назначить активного техника с доступом к филиалу и принять заявку. Это один локальный транзакционный use case; отдельное принятие заявки без назначенного активного заказа запрещено.
6. Начать диагностику → сохранить смету → согласовать.
7. Запланировать работы → начать ремонт.
8. Зарезервировать запчасть: API обращается к mock-сервису 1С.
9. Завершить ремонт → пройти контроль качества → выдать оборудование.

В v1.0.0 реализованы композитный сценарий создания/назначения/принятия заказа, планирование с 30-минутным буфером и проверкой филиала, WorkLog, RepairTask, контроль качества/REWORK, версионные сметы, уведомления, вложения, retention и маскирование ПДн в аудите, RBAC, PWA-навигация, аналитика/CSV, CI и немецкий публичный сайт. Адаптер 1С реализует рабочий контракт rev 1 против mock; для production-совместимости требуется подключение и проверка реальной конфигурации 1С:Предприятие 8.3.

## Структура

```text
src/ServiceFlow.Domain          доменные агрегаты (Equipment, Operations)
src/ServiceFlow.Application     сценарии, контракты, интерфейсы репозиториев
src/ServiceFlow.Infrastructure  EF Core, Identity, репозитории, миграции
src/ServiceFlow.Integration.OneC  HTTP-адаптер 1С
src/ServiceFlow.Api             minimal API, auth, CSRF, OpenAPI
frontend/                       React + TypeScript + Vite
analytics/                      FastAPI-аналитика + outbox worker
onec-mock/                      1С-совместимый HTTP mock
tests/                          xUnit unit + integration
docs/                           архитектура, API, БД, контракт 1С
```

## Локальная разработка

```bash
# backend
dotnet tool restore
dotnet build ServiceFlow.sln -c Release
dotnet test ServiceFlow.sln -c Release

# frontend
cd frontend
npm ci
npm run build
npm test
npm run dev

# аналитика
python -m pip install -r analytics/requirements.txt
python -m pytest -q analytics
uvicorn app:app --app-dir analytics --reload
```

Для локального запуска API задайте `SERVICEFLOW_CONNECTION`, `Authentication__SeedUserName`, `Authentication__SeedPassword`, `Branches__SeedCode`, `Branches__SeedName`, `Branches__SeedDisplayTimezone`, при необходимости `OneC__BaseUrl`. Без `OneC__BaseUrl` используется встроенная in-memory замена 1С.

## Безопасность

- Все изменяющие запросы защищены cookie-аутентификацией Identity и antiforgery (`X-CSRF-TOKEN`).
- Авторизация проверяется на сервере ролевыми политиками.
- Пароли хешируются ASP.NET Core Identity.
- Демонстрационные учётные данные и `.env` нельзя использовать в production.
- Реальный 1С никогда не вызывается напрямую из браузера.

## Ограничения

- Адаптер 1С проверен на `onec-mock/` по контракту rev 1, а не на живой конфигурации 1С:Предприятие 8.3; для production нужны согласование каталогов, идентификаторов, аутентификации и проверка реального HTTP-сервиса.
- Проект является учебно-портфолио релизом, а не production-сертифицированной системой: используйте одноразовые локальные данные, уникальные секреты и HTTPS за доверенным reverse proxy.
- Docker-сборки и Playwright E2E описаны в `.github/workflows/ci.yml`, но локально в среде сборки не запускались; E2E требует Docker Compose и созданного пользователя с ролью Technician.
- Для `analytics/` нужны все зависимости из `analytics/requirements.txt` (включая `pika` для RabbitMQ worker/consumer): `pip install -r analytics/requirements.txt`.
- Аналитика и outbox-проекции реализованы на базовом уровне; контракт бизнес-событий с внешними системами пока не валидирован.
- Аутентификация — локальные учётные записи ASP.NET Core Identity; внешний SSO/LDAP, email/SMS-уведомления не реализованы.
- Вложения хранятся локально; для production нужны S3-совместимое хранилище и регламент backup/retention.

См. `docs/architecture.md`, `docs/api.md`, `docs/database.md`, `docs/integration-1c.md`, `README.md`.
