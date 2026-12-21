# ServiceFlow — Demo-Anleitung (Deutsch)

## Voraussetzungen

- Docker Compose
- Eine lokale `.env`-Datei auf Basis von `.env.example`

## Start

```bash
docker compose up -d postgres rabbitmq onec-mock
docker compose --profile migrate run --build --rm migrate
docker compose up -d --build
```

## Ablauf der Demonstration

1. **Anmeldung** als Administrator unter http://localhost:8088.
2. **Kunde und Gerät** anlegen (Bereiche Customers und Equipment).
3. **Serviceanfrage** erstellen und durch die Disposition triagieren.
4. **Reparaturauftrag** anlegen, Techniker zuweisen und Termin planen (30-Minuten-Puffer).
5. **Diagnose** erfassen und **Kostenvoranschlag** versionieren.
6. **Kundenfreigabe** einholen, **Ersatzteilreservierung** über den 1C-Mock auslösen.
7. **Reparatur abschließen**, Qualitätsprüfung durchführen und liefern.
8. **Auditprotokoll** und **Analytik-Dashboard** prüfen.
9. Optional: Anhang hochladen, PII-Maskierung, Kundenanonymisierung und 24-Monats-Bereinigung testen.

## Demo-Daten

Die Skripte `scripts/s25-demo-data.py` und `scripts/s4-demo-scenario.py` erzeugen bzw. prüfen lokale Demonstrationsdaten.
