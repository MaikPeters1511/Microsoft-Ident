# App

Anwendung mit .NET 11, Aspire 17, PostgreSQL und Angular 22 (Bootstrap 6 Alpha).
Stand: Sprach- und Theme-Umschaltung, Registrierung, E-Mail-Bestätigung, Anmeldung mit Passwort oder Passkey, Passwort-Wiederherstellung, Profilseite, 2FA per Authenticator-App, Passkey-Verwaltung, Benutzerverwaltung für Administratoren und eine Einstellungsseite mit sechs Themes, siehe die Specs zu [Anmeldung](UserStories/specs/account-authentication.openspec.md), [Profil und Themes](UserStories/specs/user-profile.openspec.md) und [Verwaltung](UserStories/specs/user-administration.openspec.md).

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

1. Anwendung (neu) starten, mit dieser Adresse registrieren und die Nachricht aus Mailpit bestätigen.
2. Anmelden und im Profil einen Passkey oder 2FA einrichten. Ohne zweiten Faktor wird die Rolle nicht vergeben.
3. **Faktoren prüfen:** Im Profil dürfen nur eigene Passkeys stehen, und 2FA darf nur aktiv sein, wenn du sie selbst eingerichtet hast. Passt etwas nicht, entferne es und ändere das Passwort.
4. Anwendung neu starten. Die Rolle wird **nur beim Start** vergeben; dabei enden alle Sitzungen des Kontos. Eine Nachricht nennt die vorhandenen Anmeldeverfahren. Schritt 3 bleibt trotzdem wichtig: Danach lässt sich ein fremdes Verfahren schwerer entfernen.
5. Mit Passkey oder mit Passwort und App-Code neu anmelden. Erst dann ist die Administration erreichbar.

Die Rolle wird nur vergeben, solange es keinen Administrator gibt. Weitere Administratoren ernennst du in der Benutzerverwaltung; auch deren Konten brauchen vorher einen Passkey oder 2FA. Prüfe vorher, wem diese Verfahren gehören.

Als Administrator kannst du den letzten zweiten Faktor nicht entfernen. Zum Wechsel der Authenticator-App ohne Passkey: erst einen Passkey hinzufügen, dann 2FA deaktivieren und neu einrichten.

Richte **mindestens zwei** Administratoren ein. Geht der einzige Faktor verloren, muss eine andere Person mit Administratorrolle die Rolle entziehen und nach der Neueinrichtung wieder geben (bei einem Konto, das nur 2FA hat, ist das Zurücksetzen erst nach dem Entziehen möglich). Für einen einzigen Administrator ohne Zugriff auf seinen Faktor und ohne Wiederherstellungscodes gibt es keinen Weg über die Oberfläche.

**Notfall:** Hat der erste Administrator nur einen **fremden** Faktor, kann er ihn nicht selbst entfernen, weil dafür eine starke Anmeldung nötig ist. Der Betrieb muss dann `Admin:InitialEmail` entfernen und in der Datenbank die Rolle des Kontos löschen (wirkt sofort, die Rolle wird je Anfrage gelesen):

```sql
DELETE FROM "AspNetUserRoles" WHERE "UserId" = (SELECT "Id" FROM "AspNetUsers" WHERE "NormalizedEmail" = UPPER('du@example.test'));
```

Danach mit dem Passwort anmelden, das fremde Verfahren entfernen und das Passwort ändern.

Eine vorhandene lokale Datenbank kann noch Administratoren ohne zweiten Faktor aus einem früheren Stand enthalten. Sie bleiben unverändert: Faktor einrichten oder das Volume zurücksetzen.

## Einstellungen und Themes
Unter `/settings` wählt man Darstellung (System, Hell, Dunkel) und unabhängig davon ein Theme: Aurora (Standard), Schiefer, Wald, Abendrot, Beere oder Kontrast. Die Seite gibt es nur mit Anmeldung ([Spec](UserStories/specs/user-profile.openspec.md)); die Wahl liegt im Konto. Sprache und Darstellung lassen sich auch ohne Anmeldung in der Kopfzeile wählen. Nach dem Abmelden behält der Browser das zuletzt verwendete Theme, sonst gilt Aurora. Die Themes sind eigene (kein Bootswatch, das für Bootstrap 5.3 gebaut ist).

Neues Theme anlegen: Wert in `src/Domain/Accounts/ColorTheme.cs`, Block in `src/web/src/_themes.scss`, Code in `core/color-themes.ts` und `public/theme-init.js`, Texte in beiden Sprachen. `ThemeStyleTests` und `Tests/E2E/ThemeTests.cs` prüfen Vollständigkeit und Lesbarkeit.

## Nordlicht beim Anmelden und Registrieren
In den Themes Aurora, Abendrot und Beere weht hinter der Karte ein Nordlicht: ein eigener WebGL-Shader ohne Bibliothek (Vorbild: Effekte von shaders.com, ohne deren Code). Nach 4,5 Sekunden steht es still und wird nicht weiter gezeichnet; bei „Bewegung reduzieren“ erscheint nur das Standbild. Kann der Browser es nicht darstellen, bleibt der CSS-Hintergrund. Spec: [sign-in-appearance](UserStories/specs/sign-in-appearance.openspec.md).

Code in `src/web/src/app/shared/aurora/` (Zeitsteuerung, WebGL, Komponente), Farben je Theme als `lights(…)` in `_themes.scss`. Welche Routen den Effekt zeigen, bestimmt `data: { aurora: true }`.

## Lokale Daten und Nachrichten
- Nachrichten werden nicht versendet, sondern von Mailpit abgefangen. Die Adresse der Oberfläche steht im Dashboard bei `mailpit` (Endpoint `ui`).
- Nachrichten, die anonyme Anfragen auslösen (Registrierung, Bestätigung erneut senden, Passwort vergessen), sind auf 3 je Art und Adresse in 15 Minuten begrenzt. Ein Neustart der API setzt die Zählung zurück.
- Fehlversuche für Adressen ohne Konto werden wie bei Konten gezählt; gespeichert wird nur ein Hash, höchstens 24 Stunden seit dem letzten Versuch ([ADR 0006](docs/adr/0006-anmeldeversuche-unbekannter-adressen.md)).
- Die Datenbank liegt im Docker-Volume `app-postgres-data`. Zurücksetzen (löscht alle lokalen Konten): Anwendung beenden, dann `docker volume rm app-postgres-data`.
- Migrationen laufen beim Start nur in Development. Neue Migration: `dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Api --output-dir Migrations` mit `ASPNETCORE_ENVIRONMENT=Development`.

2FA-Schlüssel und Wiederherstellungscodes sind mit den Data-Protection-Schlüsseln verschlüsselt. Lokal liegen diese im Benutzerprofil. Gehen sie verloren, ist 2FA bestehender Konten nicht mehr nutzbar (dann Datenbank-Volume zurücksetzen). Produktiv ist eine gesicherte, gemeinsame Schlüsselablage Pflicht.

Außerhalb von Development startet die API nur mit vollständigen Einstellungen, siehe [Zielbetrieb](#zielbetrieb). Eine fehlende oder unzulässige Einstellung nennt sie beim Namen.

Passkeys sind an die Relying-Party-ID `localhost` gebunden (`Passkeys:ServerDomain`) und funktionieren nur unter `https://localhost:4200`.

## Zielbetrieb
**Noch nicht produktionsreif:** Etappe 4c (Lasttest und Zeitmessungen auf dem Zielserver) ist offen, siehe [Checkliste](docs/security/production-checklist.md).

Die Zusammenstellung in `deploy/` startet Eingang (nginx, HTTPS), API, PostgreSQL und einen einmaligen Schritt für das Datenbankschema ([Spec](UserStories/specs/production-runtime.openspec.md), [ADR 0008](docs/adr/0008-zielbetrieb-mit-compose.md); Härtung: [ADR 0009](docs/adr/0009-haertung-des-zielbetriebs.md); Zustellung: [ADR 0010](docs/adr/0010-dauerhafte-zustellung.md); Sicherung: [ADR 0011](docs/adr/0011-sicherung-und-wiederherstellung.md); Protokolle: [ADR 0012](docs/adr/0012-protokolle-und-handbuch.md)). Von außen ist nur der Eingang erreichbar. Getestet ist sie bisher nur auf arm64 mit Docker Desktop.

**Einrichtung, Aktualisierung, regelmäßige Aufgaben, Alarme, Störungen und Wiederherstellung beschreibt das [Betriebshandbuch](docs/betrieb/handbuch.md).**

| Befehl | Zweck |
|---|---|
| `deploy/ops.sh update` | starten und aktualisieren, vorher Protokolle sichern |
| `deploy/ops.sh backup`, `check`, `restore` | Daten sichern, prüfen, wiederherstellen |
| `deploy/ops.sh logs`, `logs-check` | Protokolle sichern und prüfen |

> **Ohne die regelmäßigen Aufrufe aus dem Handbuch entsteht keine Sicherung, werden Protokolle weder gesichert noch nach Alter gelöscht, und niemand wird alarmiert.**

## Tests
Alles auf einmal (Build, alle Tests, Frontend und die Betriebstests; braucht Docker):
```bash
scripts/verify.sh
```
Die Betriebstests in `Tests/Deployment` stehen nicht in `App.slnx`. Sie starten die Zusammenstellung im eigenen Compose-Projekt `app-prod-test` mit Wegwerfwerten und räumen sie danach ab.

Einzeln:
```bash
dotnet test --solution App.slnx
```
```bash
npm run test:web
```
Die Tests in `Tests/Specs` und `Tests/E2E` starten PostgreSQL, Mailpit, API und Frontend. Port 4200 muss frei sein, also vorher `aspire stop`. Eine Dateisperre lässt beide Testprojekte nacheinander laufen.

### E2E-Tests im Browser
`Tests/E2E` nutzt Playwright mit dem **installierten Google Chrome** (eigenes, leeres Profil, ohne Fenster) und einen virtuellen Authenticator für Passkeys. Ein Browser-Download ist nicht nötig. Anderer Browser-Kanal: Environment Variable `E2E_BROWSER_CHANNEL`. Die Prüfung mit axe deckt nur einen Teil von WCAG ab und ersetzt keine Prüfung mit Screenreader und echten Geräten.

### Manuelle Prüfungen
Echte Authenticatoren, Authenticator-App und VoiceOver: [Checkliste](docs/manual-tests.md).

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
| `deploy` | Zielbetrieb mit Docker Compose |
| `scripts` | Entwicklungszertifikat, Prüfskript |
| `Tests` | Alle Tests |
| `docs/adr` | Architekturentscheidungen |
