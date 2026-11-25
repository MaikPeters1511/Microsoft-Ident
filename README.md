# App

Anwendung mit .NET 11, Aspire 17, PostgreSQL und Angular 22 (Bootstrap 6 Alpha).
Stand: Grundgerüst. Registrierung und Anmeldung folgen, siehe [Spec](UserStories/account-authentication.openspec.md).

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
