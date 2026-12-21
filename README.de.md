# ServiceFlow — Servicecenter- und Gerätemanagement

Eine Full-Stack-Plattform für Serviceanfragen, Reparaturaufträge, Ersatzteilreservierungen, 1C-Enterprise-Integration, Audit und operative Analytik.

**Status:** v1.0.0 (Portfolio-Release, 2026-12-18; erneut geprüft 2026-12-21). Die Prüfung ist dokumentiert in `docs/release-v1.0.0-evidence-2026-12-18.md`. Umsetzungsstand und Grenzen: [ROADMAP.md](ROADMAP.md).

## Technologie-Stack

- **Backend:** C# / .NET 10, ASP.NET Core Minimal APIs, EF Core, PostgreSQL 18, ASP.NET Core Identity (Cookie + CSRF)
- **Frontend:** React 19, TypeScript, Vite, PWA (Manifest + Service Worker), rollenabhängige Navigation
- **Analytik:** Python 3.12, FastAPI, psycopg, RabbitMQ-Worker/Consumer, CSV-Export
- **Integration:** 1C:Enterprise 8.3 HTTP/JSON-Vertrag (rev 1) mit lokalem Mock
- **Infrastruktur:** Docker Compose, PostgreSQL 18, RabbitMQ, nginx, lokaler Anhangsspeicher
- **Tests:** xUnit, Vitest, pytest, Playwright-E2E-Szenario (Definition in `tests/e2e`)

## Schnellstart

```bash
cp .env.example .env
# POSTGRES_PASSWORD, ADMIN_PASSWORD, ANALYTICS_API_KEY, RABBITMQ_PASSWORD setzen
docker compose up -d postgres rabbitmq onec-mock
docker compose --profile migrate run --build --rm migrate
docker compose up -d --build
```

- Oberfläche: http://localhost:8088
- API / OpenAPI: http://localhost:5080 / http://localhost:5080/openapi/v1.json
- Analytik: http://localhost:8081/analytics/v1/dashboard (Header `X-Analytics-Key`)
- 1C-Mock: http://localhost:8082/health
- RabbitMQ-Verwaltung: http://localhost:15672

## Rollen

| Rolle | Arbeitsbereich |
| --- | --- |
| Administrator | Vollzugriff, Benutzer, Filialen, Audit, Aufbewahrung, Anonymisierung |
| Dispatcher | Kunden, Geräte, Anfragen, Aufträge, Terminplanung |
| Techniker | Zugewiesene Aufträge, Diagnose, Reparatur, Anhänge, PWA |
| Lagerleiter | Ersatzteile, Reservierungen, 1C-Abgleich |
| Manager | Audit, Analytik, SLA, Aufträge |
| Kunde | Eigene Anfragen, Kostenvoranschläge, Freigaben, Anhänge |

## Funktionen

- Kunden, Kontakte, Gerätekatalog und Anlagen mit Archivierung und Anonymisierung
- Serviceanfragen, Reparaturaufträge, versionierte Kostenvoranschläge, Qualitätsprüfung
- Terminplanung mit 30-Minuten-Puffer, konfigurierbarer Fahrzeit (0–60 Min.) und Filialgrenzen
- Anhänge (PDF/PNG/JPEG, max. 10 MB) mit Audit und Zugriffskontrolle
- 1C-Integration: Nomenklatur, Bestände, idempotente Reservierung, Freigabe und Abgleich
- Append-only-Auditprotokoll mit 24-Monats-Aufbewahrung, PII-Maskierung und Kundenanonymisierung
- Analytik: MTTR, SLA, Technikerauslastung, Ersatzteilverbrauch, CSV-Export
- Öffentliche deutsche Projektseite unter `website/index.html` und Demo-Anleitung `docs/demo-de.md`

## Verifikation

| Prüfung | Ergebnis |
| --- | --- |
| .NET Build Release | 0 Fehler / 0 Warnungen |
| Unit-Tests | 83/83 |
| Integrationstests (PostgreSQL 18.1) | 307/307 |
| Frontend | Vitest 3/3, Vite Build erfolgreich |
| Analytik | pytest 41 passed, 1 skipped |
| 1C-Mock | pytest 7 passed |

Details und Grenzen: `docs/release-v1.0.0-evidence-2026-12-18.md`, `docs/v1.0.0-blocker-fixes-2026-12-21.md`.
