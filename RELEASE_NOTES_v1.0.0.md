# ServiceFlow v1.0.0 — Release Notes (2026-12-18)

## Highlights

- Vollständige Service-Lifecycle-Plattform: Kunden, Geräte, Anfragen, Aufträge, Diagnose, Kostenvoranschläge, Terminplanung, Qualitätsprüfung, Lieferung.
- S8.5/S8.6: Anhänge (PDF/PNG/JPEG bis 10 MB, lokaler Speicher, Audit), Audit-Aufbewahrung 24 Monate, PII-Maskierung und Kundenanonymisierung.
- S5.4: Terminplanung mit 30-Minuten-Puffer, konfigurierbarer Fahrzeit (0–60 Min.) und Filialzugriffsprüfung.
- S9: PWA-Unterstützung und rollenabhängige Navigation für sechs Rollen.
- S10: Analytik mit CSV-Export, CI mit Backend-, Frontend-, Python- und Docker-Prüfungen, Playwright-E2E-Szenario, Demo-Skripte und Backup/Restore-Skripte.
- P0–P4: deutsche öffentliche Projektseite (`website/`), deutsche README (`README.de.md`), Demo-Anleitung und Screenshots.
- 1C-Mock wurde um den Vertrag rev 1 erweitert (Idempotenz, Konfliktprüfung, Abgleich, Nomenklatur, Bestände).

## Prüfnachweis

Siehe `docs/release-v1.0.0-evidence-2026-12-18.md`.

## Nachtrag 2026-12-21

- Review-Fixes: legacy `/schedule` verlangt Appointment/Branch-Check; PII-Maskierung im Audit; REWORK-Grund im UI; 1C-Vertrag rev 1.
- Zusätzlich: 1C-Timeout mit Retry/Reconciliation, `X-ServiceFlow-Token`, `OneC__TimeoutSeconds`; Techniker-Lock gegen parallele Buffer-Verletzungen.
- Prüfnachweis aktualisiert: 305/305 Integrationstests, 7/7 1C-Mock-Tests; Details in `docs/release-v1.0.0-evidence-2026-12-18.md`.
