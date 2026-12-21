# Backup und Wiederherstellung (PostgreSQL)

## Sicherung

```bash
export DATABASE_URL='postgresql://serviceflow:PASSWORD@127.0.0.1:5432/serviceflow'
export BACKUP_DIR=/sicheres/verzeichnis
./scripts/backup-postgres.sh
```

Das Skript erstellt ein Custom-Format-Dump (`pg_dump --format=custom`) und eine SHA256-Prüfsumme.

## Wiederherstellung

```bash
export DATABASE_URL='postgresql://serviceflow:PASSWORD@127.0.0.1:5432/serviceflow_test'
export BACKUP_FILE=/sicheres/verzeichnis/serviceflow-YYYYMMDDTHHMMSSZ.dump
./scripts/restore-postgres.sh
```

Die Prüfsumme wird vor dem Restore verifiziert. Die Wiederherstellung sollte immer zuerst in einer getrennten Datenbank getestet werden.
