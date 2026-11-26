# App

Anwendung mit .NET 11, Aspire 17, PostgreSQL und Angular 22 (Bootstrap 6 Alpha).
Stand: Sprach- und Theme-Umschaltung, Registrierung, E-Mail-Bestätigung, Anmeldung mit Passwort oder Passkey, Passwort-Wiederherstellung, Profilseite, 2FA per Authenticator-App, Passkey-Verwaltung und Benutzerverwaltung für Administratoren, siehe [Spec](UserStories/account-authentication.openspec.md).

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

## Ersten Administrator einrichten
Es gibt kein Standardpasswort. Die Adresse wird per Konfiguration bestimmt:

```bash
dotnet user-secrets set Admin:InitialEmail du@example.test --project src/AppHost
```

1. Anwendung (neu) starten, mit dieser Adresse registrieren und die Nachricht aus Mailpit bestätigen. War das Konto schon bestätigt, genügt der Neustart.
2. Anmelden und im Profil **sofort** 2FA oder einen Passkey einrichten. Bis dahin ist das Administratorkonto nur durch sein Passwort geschützt.
3. Abmelden und mit Passkey oder mit Passwort und App-Code neu anmelden. Erst dann ist die Administration erreichbar.

Die Rolle wird nur vergeben, solange es keinen Administrator gibt. Richte **mindestens zwei** Administratoren ein: Sobald ein Administrator einen Passkey oder 2FA besitzt, lassen sich diese nur nach starker Anmeldung ändern. Verliert er den einzigen Faktor, muss ihm eine andere Person mit Administratorrolle die Rolle entziehen und nach der Neueinrichtung wieder geben. Für einen einzigen Administrator ohne Faktor und ohne Wiederherstellungscodes gibt es keinen Weg über die Oberfläche.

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
Die Tests in `Tests/Specs` und `Tests/E2E` starten PostgreSQL, Mailpit, API und Frontend. Port 4200 muss frei sein, also vorher `aspire stop`. Eine Dateisperre lässt beide Testprojekte nacheinander laufen.

### E2E-Tests im Browser
`Tests/E2E` nutzt Playwright mit dem **installierten Google Chrome** (eigenes, leeres Profil, ohne Fenster) und einen virtuellen Authenticator für Passkeys. Ein Browser-Download ist nicht nötig. Anderer Browser-Kanal: Environment Variable `E2E_BROWSER_CHANNEL`. Die Prüfung mit axe deckt nur einen Teil von WCAG ab und ersetzt keine Prüfung mit Screenreader und echten Geräten.

## API-Beschreibung
In der Entwicklung liefert die API ihr OpenAPI-Dokument unter `/openapi/v1.json`, lokal <https://localhost:7180/openapi/v1.json> (Port laut Dashboard). Außerhalb von Development gibt es den Endpoint nicht.

## Sicherheit
[Security-Review](docs/security/review-2026-11.md) mit offenen Befunden und [Checkliste vor einem Produktivbetrieb](docs/security/production-checklist.md).

## Struktur
| Pfad | Inhalt |
|---|---|
| `src/AppHost` | Aspire-Orchestrierung |
| `src/Api`, `src/Application`, `src/Domain`, `src/Infrastructure` | Backend-Schichten |
| `src/ServiceDefaults` | Telemetrie, Health Checks, Resilienz |
| `src/web` | Angular (npm-Workspace im Repository-Root) |
| `Tests` | Alle Tests |
| `docs/adr` | Architekturentscheidungen |
