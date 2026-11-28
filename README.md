# App

Anwendung mit .NET 11, Aspire 17, PostgreSQL und Angular 22 (Bootstrap 6 Alpha).
Stand: Sprach- und Theme-Umschaltung, Registrierung, E-Mail-Bestätigung, Anmeldung mit Passwort oder Passkey, Passwort-Wiederherstellung, Profilseite, 2FA per Authenticator-App, Passkey-Verwaltung, Benutzerverwaltung für Administratoren und eine Einstellungsseite mit sechs Themes, siehe [Spec](UserStories/account-authentication.openspec.md) und [Themes-Spec](UserStories/specs/user-profile.openspec.md).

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
**Noch nicht produktionsreif:** Etappe 4b (Logs, Betriebshandbuch, Lasttest) ist offen, siehe [Checkliste](docs/security/production-checklist.md).

Die Zusammenstellung in `deploy/` startet Eingang (nginx, HTTPS), API, PostgreSQL und einen einmaligen Schritt für das Datenbankschema ([Spec](UserStories/specs/production-runtime.openspec.md), [ADR 0008](docs/adr/0008-zielbetrieb-mit-compose.md); Härtung: [ADR 0009](docs/adr/0009-haertung-des-zielbetriebs.md)). Von außen ist nur der Eingang erreichbar. Getestet ist sie bisher nur auf arm64 mit Docker Desktop.

### Voraussetzungen
- Server mit Docker und Compose
- **interner DNS-Name** (keine IP-Adresse). Eine spätere Änderung macht vorhandene Passkeys unbrauchbar.
- Zertifikat und Schlüssel für diesen Namen als PEM-Dateien; alle Geräte vertrauen der ausstellenden Stelle
- Mailserver mit STARTTLS oder TLS
- **Zertifikat für die Datenbank** mit dem Namen `db`, mit privatem Schlüssel, und das Zertifikat der ausstellenden Stelle
- **Zertifikat für die Schlüssel der Anwendung** (RSA, PEM, Schlüssel ohne Passwort; selbstsigniert genügt)
- **Sperrliste per HTTP:** Das Zertifikat des Mailservers (und jedes Zwischenzertifikat) muss die Adresse einer Sperrliste mit `http://` nennen, die aus dem API-Container erreichbar ist. `ldap://` genügt nicht. Ohne abrufbare Liste wird **nichts versendet**. Der Start gelingt trotzdem; der Fehler steht nur im Log der API (`unable to get certificate CRL`).

Die Adresse der Sperrliste zeigt zum Beispiel:
```bash
openssl x509 -in mail.crt -noout -ext crlDistributionPoints
```

Das Zertifikat für die Schlüssel lässt sich so erzeugen. **Nur im Ordner für die Geheimnisse ausführen** (`deploy/secrets` oder außerhalb des Repositorys): Die Dateien haben keine Endung, anderswo im Repository würde Git den privaten Schlüssel nicht ignorieren.
```bash
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=app-data-protection" -keyout DataProtection__CertificateKey -out DataProtection__Certificate
```
> **Sichern Sie dieses Paar getrennt vom Server.** Geht es verloren, ist die 2FA aller Konten unbrauchbar.

### Einrichten
1. `deploy/.env.example` nach `deploy/.env` kopieren und anpassen.
2. Den Ordner aus `SECRETS_DIR` mit den 18 dort beschriebenen Dateien anlegen (die Schlüssel für die Sicherung: siehe [Sicherung und Wiederherstellung](#sicherung-und-wiederherstellung)) (`DataProtection__PreviousCertificates` bleibt anfangs leer) und vor anderen Benutzern des Servers schützen. Beide sind von Git ignoriert.
3. Bei einer internen Zertifizierungsstelle deren `ca.crt` in einen eigenen Ordner legen und `CA_DIR` darauf setzen.

Die Datenbankkonten und ihre Passwörter werden beim ersten Start der leeren Datenbank angelegt. Eine spätere Änderung der Dateien ändert sie in der Datenbank nicht. Eine mit Etappe 1 angelegte Datenbank hat die Konten nicht; ein Umzug ist nicht vorgesehen.

| Konto | benutzt von | darf |
|---|---|---|
| `postgres` | nur Einrichtung und Notfall | alles |
| `app_owner` | Schemaschritt und Wiederherstellung | das Schema ändern |
| `app_backup` | Sicherung | nur lesen |
| `app_api` | laufende API | Daten lesen und ändern; das Admin-Protokoll nur lesen und ergänzen |

### Zertifikat für die Schlüssel wechseln
1. Das **bisherige** Zertifikat und seinen Schlüssel hintereinander an `DataProtection__PreviousCertificates` anhängen (zwischen den Blöcken muss ein Zeilenumbruch bleiben).
2. Das neue Paar in `DataProtection__Certificate` und `DataProtection__CertificateKey` schreiben.
3. Den Startbefehl mit `--force-recreate` ausführen.

**Frühere Paare dauerhaft behalten.** Vorhandene Daten bleiben mit den alten Schlüsseln geschützt. Passt kein Zertifikat zu den vorhandenen Schlüsseln, startet die API nicht und nennt `DataProtection:Certificate`. Der Ablauf der Gültigkeit allein stört nicht: Mit einem abgelaufenen Zertifikat bleiben die Daten lesbar.

### HSTS und Ressourcengrenzen
Der Eingang sendet HSTS für ein Jahr (ohne Subdomains und Preload). Browser verweigern in dieser Zeit für den Namen jede Verbindung ohne gültiges Zertifikat.

Alle Dienste laufen ohne Root-Rechte, ohne Linux Capabilities und mit nur lesbarem Dateisystem. Die Grenzen für Arbeitsspeicher und Prozesse stehen in `deploy/.env.example` und lassen sich anpassen. Sie sind nicht unter Last erprobt.

### Starten und aktualisieren
Derselbe Befehl startet und aktualisiert; vor der API läuft der Schemaschritt. Scheitert er, startet die API nicht. Eine Aktualisierung ohne Unterbrechung ist nicht zugesichert und nicht getestet.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --build --wait
```
Logs der API:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env logs api
```
Der Eingang protokolliert von jeder Adresse nur den Pfad. Außerhalb von `/api/` stehen in seinem Fehlerprotokoll nur kritische Meldungen; abgelehnte Anfragen erkennt man am Statuscode im Zugriffsprotokoll.
> **Wurde ein früherer Stand betrieben,** enthalten die Protokolle des Eingangs **Tokens aus den Links** zum Bestätigen und Zurücksetzen. Beim Aktualisieren wird der Container des Eingangs neu erstellt; die von Docker gehaltenen Protokolle des alten Containers verschwinden dabei. **Kopien** (weitergeleitete oder gesicherte Protokolle) als vertraulich behandeln und löschen. Wer sie lesen konnte, konnte noch gültige, unbenutzte Links verwenden.
Die Daten liegen in den Volumes `app-prod_db` und `app-prod_keys`. **Beide gehören zusammen,** ebenso die Zertifikate für die Schlüssel; `down -v` löscht die Volumes.

### Zustellung überwachen
Nachrichten werden in der Datenbank gespeichert und bis zu 24 Stunden lang erneut zugestellt ([ADR 0010](docs/adr/0010-dauerhafte-zustellung.md)). Sofort aufgegeben wird nur, wenn der Mailserver die Nachricht oder den Empfänger endgültig ablehnt.

**Ohne den regelmäßigen Prüfbefehl alarmiert niemand.** Er läuft im Container der API:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-check
```
| Exitcode | Bedeutung |
|---|---|
| 0 | nichts zu melden |
| 1 | gescheiterte Nachricht oder Registrierung, oder eine Nachricht ist länger als 15 Minuten offen |
| 2 | Prüfung nicht möglich (Datenbank) |

**Jeder Exitcode ungleich 0 soll alarmieren,** auch wenn der Aufruf selbst scheitert, weil die API nicht läuft. Die Ausgabe nennt Art, Anzahl und Alter, keine Adressen. Beispiel für cron (Pfad und Benachrichtigung selbst einsetzen):
```bash
*/5 * * * * cd /pfad/zum/repository && docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-check || /pfad/zur/eigenen/benachrichtigung
```
Nach behobener Störung alle gescheiterten Nachrichten erneut zustellen (sie bekommen wieder 24 Stunden):
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-retry
```
Gescheitertes verwerfen (auch die Vermerke über Registrierungen):
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-discard
```
Ohne Zutun wird Gescheitertes nach 7 Tagen gelöscht, Zugestelltes nach wenigen Minuten.

**Grenzen:**
- Scheitert schon das **Speichern** einer Nachricht, fehlt sie; das steht nur im Log der API („it has been discarded“), der Prüfbefehl meldet es nicht.
- Bricht die API direkt nach dem Versand ab, kann eine Nachricht doppelt ankommen.
- Offene Registrierungen und Anforderungen wie „Passwort vergessen“ gehen bei einem Neustart verloren.
- In der Datenbank stehen die Empfängeradressen offener und gescheiterter Nachrichten.

Beim Aktualisieren aus Etappe 2 genügt der Startbefehl; der Schemaschritt legt die neuen Tabellen an. Die API startet nur, wenn die Datenbank erreichbar ist.

### Erster Administrator
Es gilt der Ablauf aus [Ersten Administrator einrichten](#ersten-administrator-einrichten) einschließlich der Prüfung der Faktoren. Die Adresse steht in `ADMIN_INITIAL_EMAIL`. Nach dem Eintragen den Startbefehl ausführen. Für den Neustart in Schritt 4:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env restart api
```
Danach `ADMIN_INITIAL_EMAIL` wieder leeren und den Startbefehl erneut ausführen.

**Notfall im Zielbetrieb:** Das SQL aus dem Notfallweg läuft mit dem Verwalterkonto im Container der Datenbank:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec db psql -U postgres -d appdb
```

## Sicherung und Wiederherstellung
Eine Sicherung enthält die **Datenbank und die Schlüssel der Anwendung** als ein Ganzes, verschlüsselt und signiert mit GnuPG ([Spec](UserStories/specs/production-runtime.openspec.md), [ADR 0011](docs/adr/0011-sicherung-und-wiederherstellung.md)). Sie läuft im laufenden Betrieb und liest die Datenbank mit einem Konto, das nur lesen darf.

> **Ohne die Einrichtung unten entsteht keine Sicherung, und niemand wird alarmiert.**

### Schlüssel erzeugen (einmalig)
Zwei Schlüsselpaare ohne Ablaufdatum. Auf einem **anderen Rechner** als dem Server, in einem neuen Ordner **außerhalb des Repositorys** (die privaten Schlüssel würde Git nicht ignorieren):
```bash
docker run --rm -it --network none -v "$PWD:/out" -w /out --entrypoint bash postgres:18.6
```
In der Shell des Containers zuerst das Paar zum **Verschlüsseln**; GnuPG fragt dabei nach einem Passwort für den privaten Schlüssel:
```bash
export GPG_TTY=$(tty) GNUPGHOME=$(mktemp -d)
gpg --quick-generate-key app-backup-encryption rsa3072 encr never
gpg --armor --export > backup_encryption.pub
gpg --armor --export-secret-keys > restore_decryption.key
```
Dann das Paar zum **Signieren**, ohne Passwort, weil der Server unbeaufsichtigt signiert:
```bash
export GNUPGHOME=$(mktemp -d)
gpg --batch --pinentry-mode loopback --passphrase '' --quick-generate-key app-backup-signing rsa3072 sign never
gpg --armor --export > backup_signing.pub
gpg --batch --pinentry-mode loopback --passphrase '' --armor --export-secret-keys > backup_signing.key
```
| Datei | Ablage |
|---|---|
| `backup_encryption.pub`, `backup_signing.key`, `backup_signing.pub` | `SECRETS_DIR` auf dem Server |
| `restore_decryption.key` und sein Passwort | **nicht auf dem Server**, getrennt und sicher aufbewahren. **Geht er verloren, sind alle Sicherungen unbrauchbar.** |
| `backup_signing.pub` (Kopie) | zusätzlich außerhalb des Servers; damit prüft die Wiederherstellung die Herkunft |

### Einrichten
1. `db_backup_password` (neues Passwort, nur dieses Wort) und die drei Schlüsseldateien in `SECRETS_DIR` legen. Wie die übrigen Dateien müssen sie für die Container lesbar sein.
2. Den Zielordner anlegen, für den Benutzer **1654** beschreibbar machen und in `.env` als `BACKUP_DIR` mit absolutem Pfad eintragen. Er muss auf ein **anderes Gerät** führen oder dorthin kopiert werden; eine Sicherung auf demselben Server hilft bei dessen Ausfall nicht.
   **Bei einem Netzlaufwerk prüfen, dass es eingebunden ist:** Bleibt sonst der leere Einhängepunkt übrig, landet die Sicherung unbemerkt auf dem Server.
3. Sichern und prüfen mindestens täglich aufrufen, zum Beispiel mit cron (Pfad und Benachrichtigung selbst einsetzen). **Jeder Exitcode ungleich 0 soll alarmieren.**
```bash
15 2 * * * cd /pfad/zum/repository && deploy/ops.sh backup || /pfad/zur/eigenen/benachrichtigung
15 * * * * cd /pfad/zum/repository && deploy/ops.sh check || /pfad/zur/eigenen/benachrichtigung
```
`deploy/ops.sh` verwendet `deploy/compose.yaml` und `deploy/.env`.

| Exitcode von `check` | Bedeutung |
|---|---|
| 0 | die neueste Sicherung ist gültig signiert, unversehrt und höchstens 26 Stunden alt |
| 1 | keine Sicherung, oder die neueste ist zu alt, beschädigt, fremd signiert oder aus der Zukunft |
| 2 | Prüfung nicht möglich, etwa weil der Ordner fehlt |

Nach einer erfolgreichen Sicherung werden Sicherungen gelöscht, die älter als 14 Tage sind (`BACKUP_RETENTION_DAYS`, 1 bis 9999). Die neue bleibt immer, andere Dateien bleiben unberührt.

### Vorhandene Datenbank nachrüsten
Das Konto `app_backup` entsteht beim ersten Start einer leeren Datenbank. Wurde die Datenbank früher angelegt, **vor dem Aktualisieren** `db_backup_password` anlegen, den Datenbank-Container neu erstellen (die Daten bleiben im Volume):
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait db
```
Dann das Konto einmalig anlegen und danach den Startbefehl ausführen. Ohne das Konto scheitert der Schemaschritt.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d appdb <<'SQL'
\set backup `cat /run/secrets/db_backup_password`
CREATE ROLE app_backup LOGIN PASSWORD :'backup';
GRANT CONNECT ON DATABASE appdb TO app_backup;
SQL
```

### Getrennt sichern
Nicht in der Sicherung enthalten und trotzdem nötig: alle Dateien aus `SECRETS_DIR` (vor allem das Zertifikat für die Schlüssel samt allen früheren), `.env`, die Zertifizierungsstelle aus `CA_DIR`, `restore_decryption.key` mit Passwort und `backup_signing.pub`.

### Wiederherstellen
Nur in eine **leere** Umgebung, etwa auf einem neuen Server. Vorhandene Daten werden nie überschrieben.
1. Repository, `SECRETS_DIR`, `.env` und `CA_DIR` aus der getrennten Sicherung zurückspielen; `BACKUP_DIR` auf den Ordner mit der Sicherung setzen. Läuft der alte Server noch, anhalten.
2. Einen Ordner mit `restore_decryption.key`, `restore_passphrase` (leere Datei, wenn der Schlüssel keines hat) und `restore_signing.pub` **aus der getrennten Aufbewahrung** anlegen, für den Benutzer 1654 lesbar, und als `RESTORE_DIR` eintragen.
3. Images bauen:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env build
```
4. Prüfen lassen. Es wird noch nichts geändert:
```bash
deploy/ops.sh restore app-backup-20261128T020000Z
```
**Den angezeigten Zeitpunkt prüfen.** Wer in den Zielordner schreiben kann, kann eine ältere, echte Sicherung als neueste ausgeben, indem er neuere löscht.

5. Wiederherstellen:
```bash
deploy/ops.sh restore app-backup-20261128T020000Z --confirm
```
6. Den Startbefehl ausführen. Der Schemaschritt wartet dabei **gut eine Minute** und macht dann alle Sitzungen, gemerkten Geräte und früher versendeten Links ungültig und verwirft gespeicherte Nachrichten. Erst danach nimmt die API Anfragen an.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --build --wait
```
7. `RESTORE_DIR` aus `.env` entfernen und den Ordner samt privatem Schlüssel vom Server löschen.

**Nach einem Abbruch** ist das Ziel unbrauchbar; die Anwendung startet nicht, und ein zweiter Versuch wird abgelehnt. Das **neue** Ziel samt Volumes neu anlegen und bei Schritt 4 beginnen.
> **Achtung:** Der folgende Befehl löscht Datenbank und Schlüssel dieses Compose-Projekts unwiderruflich. Nur auf dem neuen, noch leeren Ziel ausführen, **niemals** auf dem laufenden Betrieb.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env down -v
```

### Prüfliste nach der Wiederherstellung
Die Daten haben den Stand der Sicherung. Deshalb:
- [ ] Zeitraum zwischen Sicherung und Ausfall bestimmen.
- [ ] Seitdem gesperrte Konten erneut sperren, entzogene Administratorrollen erneut entziehen.
- [ ] Seitdem gelöschte Konten erneut löschen.
- [ ] Betroffene informieren: **Frühere Passwörter gelten wieder**, entfernte Passkeys ebenfalls, Änderungen an der 2FA sind rückgängig, und **verbrauchte Wiederherstellungscodes sind wieder gültig**. Passwort ändern, Passkeys prüfen, 2FA neu einrichten.
- [ ] Seitdem angelegte Konten fehlen; die Personen müssen sich neu registrieren.
- [ ] Einträge im Admin-Protokoll aus diesem Zeitraum fehlen.
- [ ] Prüfbefehle für Zustellung und Sicherung wieder einrichten und eine neue Sicherung erstellen.

### Probe und Grenzen
**Die Wiederherstellung regelmäßig auf einem getrennten Rechner proben.** Der Prüfbefehl kann nicht belegen, dass sich eine Sicherung entschlüsseln lässt, denn dem Server fehlt der private Schlüssel.
- Höchstens 24 Stunden Datenverlust gilt nur bei täglichem, erfolgreichem Aufruf. Die Dauer einer Wiederherstellung ist nicht zugesichert.
- Wer den Server beherrscht, kann gültig signierte Sicherungen erzeugen.
- Wer in den Zielordner schreiben kann, kann Sicherungen löschen oder ältere, echte übrig lassen. Dagegen helfen nur Kopien außerhalb seiner Reichweite.
- Gelöschte Konten stehen bis zum Ende der Aufbewahrungsfrist in Sicherungen.
- Vermerke über benutzte Einmalcodes und Passkey-Anfragen seit der Sicherung fehlen nach der Wiederherstellung.
- Erprobt nur auf arm64 mit Docker Desktop; Dateirechte des Zielordners unter Linux sind ungeprüft.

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
