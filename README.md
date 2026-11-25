# App

Anwendung mit .NET 11, Aspire 17, PostgreSQL und Angular 22 (Bootstrap 6 Alpha).
Stand: Sprach- und Theme-Umschaltung, Registrierung, E-Mail-Bestätigung, Anmeldung mit Passwort oder Passkey, Passwort-Wiederherstellung, Profilseite, 2FA per Authenticator-App und Passkey-Verwaltung. Die Administration folgt, siehe [Spec](UserStories/account-authentication.openspec.md).

## Voraussetzungen
- .NET 11 SDK
- Node.js `^22.22.3`, `^24.15.0` oder `>=26`
- Docker (laufend)
- Aspire CLI 17: `dotnet tool update --global Aspire.Cli --version 17.0.0`
- Vertrauenswürdiges HTTPS-Entwicklungszertifikat: `dotnet dev-certs https --trust`

## Einmalig einrichten
```bash
npm install
```
```bash
scripts/export-dev-cert.sh
```
Das Skript legt Zertifikat **und unverschlüsselten privaten Schlüssel** in `.certs/` ab (von Git ignoriert).

## Starten
```bash
aspire run
```
Frontend: <https://localhost:4200>. Den Link zum Dashboard gibt der Befehl aus. `/api` wird an die API weitergeleitet.

## Lokale Daten und Nachrichten
- Nachrichten werden nicht versendet, sondern von Mailpit abgefangen. Die Adresse der Oberfläche steht im Dashboard bei `mailpit` (Endpoint `ui`).
- Die Datenbank liegt im Docker-Volume `app-postgres-data`. Zurücksetzen (löscht alle lokalen Konten): Anwendung beenden, dann `docker volume rm app-postgres-data`.
- Migrationen laufen beim Start nur in Development. Neue Migration: `dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Api --output-dir Migrations` mit `ASPNETCORE_ENVIRONMENT=Development`.

2FA-Schlüssel und Wiederherstellungscodes sind mit den Data-Protection-Schlüsseln verschlüsselt. Lokal liegen diese im Benutzerprofil. Gehen sie verloren, ist 2FA bestehender Konten nicht mehr nutzbar (dann Datenbank-Volume zurücksetzen). Produktiv ist eine gesicherte, gemeinsame Schlüsselablage Pflicht.

Passkeys sind an die Relying-Party-ID `localhost` gebunden (`Passkeys:ServerDomain`) und funktionieren nur unter `https://localhost:4200`.

## Tests
```bash
dotnet test --solution App.slnx
```
```bash
npm run test:web
```
Die Tests in `Tests/Specs` starten PostgreSQL, Mailpit, API und Frontend; Port 4200 muss frei sein.

## Struktur
| Pfad | Inhalt |
|---|---|
| `src/AppHost` | Aspire-Orchestrierung |
| `src/Api`, `src/Application`, `src/Domain`, `src/Infrastructure` | Backend-Schichten |
| `src/ServiceDefaults` | Telemetrie, Health Checks, Resilienz |
| `src/web` | Angular (npm-Workspace im Repository-Root) |
| `Tests` | Alle Tests |
| `docs/adr` | Architekturentscheidungen |
