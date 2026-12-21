# ServiceFlow v1.0.0 — Prüfnachweis (Stand 2026-12-21)

## Lokal ausgeführt

| Prüfung | Ergebnis |
| --- | --- |
| `dotnet build ServiceFlow.sln -c Release` | 0 Fehler / 0 Warnungen |
| Unit-Tests (`ServiceFlow.UnitTests`) | 83/83 passed |
| Integrationstests mit PostgreSQL 18.1 (127.0.0.1:55432) | 307/307 passed |
| Frontend `npm test` | 3/3 passed |
| Frontend `npm run build` (`tsc --noEmit && vite build`) | erfolgreich |
| `pytest` in `analytics/` | 41 passed, 1 skipped |
| `pytest` in `onec-mock/` | 7 passed |

Die Integrationstests enthalten die neuen Regressionen für:
- legacy `/schedule` ohne Appointment (409);
- Audit-PII-Maskierung für `Manager`;
- 1C-Timeout: drei Versuche mit demselben `requestId`, Zustand `Timeout` und anschließende Wiederaufnahme/Reconciliation;
- parallele Appointment-Anfragen für denselben Techniker mit 15-Minuten-Abstand (30-Minuten-Buffer: genau ein Gewinner);
- 1C-Mock: `partial`, `payloadHash`-Konflikt und `X-ServiceFlow-Token`.

## In CI definiert (nicht lokal ausgeführt)

- Docker-Builds für API, Frontend, Analytics und 1C-Mock.
- Playwright-E2E-Job `e2e` gegen Docker Compose (voller UI-Reparaturzyklus, Seed `E2E Technician`).
- Gitleaks-Secret-Scan.

Hinweis: Die lokale Umgebung hatte kein Docker; deshalb sind Docker-Builds, Compose-Start und Playwright-E2E nicht lokal ausgeführt, sondern nur in `.github/workflows/ci.yml` definiert.

## Blockierende Review-Punkte (2026-12-21)

Behoben: Planungs-Bypass, PII in Audit Logs, REWORK ohne Grund, 1C-Vertragslücken, Timeout-Verlust, fehlende Techniker-Synchronisation. Details: `docs/v1.0.0-blocker-fixes-2026-12-21.md`.

## Hinweise und Grenzen

- Die echte 1C:Enterprise-Konfiguration wird nicht ersetzt; der Mock entspricht dem Arbeitsvertrag rev 1. `X-ServiceFlow-Token` und `OneC__TimeoutSeconds` sind konfigurierbar.
- Migrationen wurden auf einer entleerten Testdatenbank geprüft; vor produktiven Migrationen sind Datenaudit und Backups erforderlich.
- `analytics/` benötigt die vollständigen Abhängigkeiten aus `analytics/requirements.txt` (inklusive `pika`).
- Das Release ist ein Portfolio-/Demo-Release, kein production-zertifiziertes System.
