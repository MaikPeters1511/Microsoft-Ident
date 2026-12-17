# Betriebshandbuch

Für den Betrieb der Zusammenstellung in [`deploy/`](../../deploy). Anforderungen und Grenzen stehen in der [Spec](../../UserStories/specs/production-runtime.openspec.md), offene Punkte in der [Checkliste](../security/production-checklist.md).

> **Die Anwendung ist noch nicht produktionsreif.** Es gibt keinen Lasttest, und nichts ist auf einem echten Server oder unter Linux erprobt.

**So liest man die Befehle:** Alle werden im Wurzelordner des Repositorys ausgeführt. Befehle mit der Markierung **(ungeprüft)** sind so noch nie gelaufen. Die übrigen liefen in einer Wegwerf-Umgebung auf macOS mit Docker Desktop (arm64), dort mit anderen Compose-Optionen (eigener Projektname und eigene Einstellungsdatei). `deploy/ops.sh` ohne Angaben verwendet `deploy/compose.yaml` und `deploy/.env`; **diese Vorgabe ist ungeprüft.**

## Inhalt
- [Überblick](#überblick)
- [Einrichtung](#einrichtung)
- [Starten und aktualisieren](#starten-und-aktualisieren)
- [Regelmäßige Aufgaben](#regelmäßige-aufgaben)
- [Alle Befehle](#alle-befehle)
- [Alarme](#alarme)
- [Störungen](#störungen)
- [Zertifikate, Passwörter und Schlüssel wechseln](#zertifikate-passwörter-und-schlüssel-wechseln)
- [Konten löschen und Datenexport](#konten-löschen-und-datenexport)
- [Sicherheitsvorfall](#sicherheitsvorfall)
- [Wiederherstellung](#wiederherstellung)
- [Protokolle und Datenschutz](#protokolle-und-datenschutz)

## Überblick
| Dienst | Aufgabe |
|---|---|
| `web` | Eingang (nginx): HTTPS, Oberfläche, Weiterleitung an die API. Nur er ist von außen erreichbar. |
| `api` | Anwendung |
| `db` | PostgreSQL |
| `migrate` | Schemaschritt; läuft vor jedem Start der API und endet |
| `backup`, `backup-check`, `restore` | laufen nur auf Aufruf über `deploy/ops.sh` |

Die Daten liegen in den Volumes `app-prod_db` und `app-prod_keys`. **Beide gehören zusammen,** ebenso die Zertifikate für die Schlüssel der Anwendung. `docker compose … down -v` löscht die Volumes.

| Datenbankkonto | benutzt von | darf |
|---|---|---|
| `postgres` | Einrichtung und Notfall | alles |
| `app_owner` | Schemaschritt und Wiederherstellung | das Schema ändern |
| `app_backup` | Sicherung | nur lesen |
| `app_api` | laufende API | Daten lesen und ändern; das Admin-Protokoll nur lesen und ergänzen |

**Wer Docker auf dem Server steuern darf, hat Verwalterrechte:** Er kann Daten, Geheimnisse und Protokolle lesen und ändern.

Nicht vorhanden: mehrere API-Instanzen, Aktualisierung ohne Unterbrechung, eigene Benachrichtigungswege, Metriken-Ansicht, zentrale Protokollsuche.

## Einrichtung
### Voraussetzungen
- Server mit Docker und Compose
- **interner DNS-Name** (keine IP-Adresse). Eine spätere Änderung macht vorhandene Passkeys unbrauchbar.
- Zertifikat und Schlüssel für diesen Namen als PEM-Dateien; alle Geräte vertrauen der ausstellenden Stelle
- Mailserver mit STARTTLS oder TLS
- Zertifikat für die Datenbank mit dem Namen `db`, mit privatem Schlüssel, und das Zertifikat der ausstellenden Stelle
- Zertifikat für die Schlüssel der Anwendung (RSA, PEM, Schlüssel ohne Passwort; selbstsigniert genügt)
- **Sperrliste per HTTP:** Das Zertifikat des Mailservers und jedes Zwischenzertifikat muss die Adresse einer Sperrliste mit `http://` nennen, die aus dem API-Container erreichbar ist. `ldap://` genügt nicht. Ohne abrufbare Liste wird **nichts versendet**; der Start gelingt trotzdem.

Die Adresse der Sperrliste zeigt zum Beispiel:
```bash
openssl x509 -in mail.crt -noout -ext crlDistributionPoints
```

### Zertifikat für die Schlüssel der Anwendung
**Nur im Ordner für die Geheimnisse ausführen** (`deploy/secrets` oder außerhalb des Repositorys): Die Dateien haben keine Endung, anderswo im Repository würde Git den privaten Schlüssel nicht ignorieren.
```bash
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=app-data-protection" -keyout DataProtection__CertificateKey -out DataProtection__Certificate
```
> **Sichern Sie dieses Paar getrennt vom Server.** Geht es verloren, ist die 2FA aller Konten unbrauchbar.

### Schlüssel für die Sicherung erzeugen
Zwei GnuPG-Schlüsselpaare ohne Ablaufdatum. Auf einem **anderen Rechner** als dem Server, in einem neuen Ordner **außerhalb des Repositorys**. Container starten **(ungeprüft: der Aufruf mit Terminal)**:
```bash
docker run --rm -it --network none -v "$PWD:/out" -w /out --entrypoint bash postgres:18.6
```
Darin zuerst das Paar zum **Verschlüsseln**; GnuPG fragt nach einem Passwort für den privaten Schlüssel **(ungeprüft: die Abfrage; mit vorgegebenem Passwort geprüft)**:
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
| `restore_decryption.key` und sein Passwort | **nicht auf dem Server**, getrennt und sicher. **Geht er verloren, sind alle Sicherungen unbrauchbar.** |
| `backup_signing.pub` (Kopie) | zusätzlich außerhalb des Servers; damit prüft die Wiederherstellung die Herkunft |

### Einstellungen und Geheimnisse
1. [`deploy/.env.example`](../../deploy/.env.example) nach `deploy/.env` kopieren und anpassen.
2. Den Ordner aus `SECRETS_DIR` mit den 18 dort beschriebenen Dateien anlegen (`DataProtection__PreviousCertificates` bleibt anfangs leer) und vor anderen Benutzern des Servers schützen. Die Dateien müssen für die Container lesbar sein.
3. Bei einer internen Zertifizierungsstelle deren `ca.crt` in einen eigenen Ordner legen und `CA_DIR` darauf setzen.
4. Ordner für die Sicherung anlegen, für den Benutzer **1654** beschreibbar machen und als `BACKUP_DIR` (absoluter Pfad) eintragen **(ungeprüft unter Linux)**. Er muss auf ein **anderes Gerät** führen oder dorthin kopiert werden. **Bei einem Netzlaufwerk prüfen, dass es eingebunden ist;** sonst landet die Sicherung unbemerkt auf dem Server.
5. Ordner für die Protokolle anlegen, der nur dem Konto gehört, das die Befehle ausführt, und als `LOG_DIR` (absoluter Pfad) eintragen **(ungeprüft)**:
```bash
install -d -m 700 /var/lib/app-protokolle
```

Die Datenbankkonten und ihre Passwörter entstehen beim ersten Start der leeren Datenbank. Eine spätere Änderung der Dateien ändert sie in der Datenbank **nicht** ([Passwörter wechseln](#passwort-eines-datenbankkontos-wechseln)). Eine mit Etappe 1 angelegte Datenbank hat die Konten nicht; ein Umzug ist nicht vorgesehen.

HSTS gilt ein Jahr (ohne Subdomains und Preload): Browser verweigern in dieser Zeit für den Namen jede Verbindung ohne gültiges Zertifikat. Alle Dienste laufen ohne Root-Rechte, ohne Linux Capabilities und mit nur lesbarem Dateisystem. Die Grenzen für Speicher und Prozesse stehen in `.env.example`; sie sind nicht unter Last erprobt.

### Erster Administrator
Es gilt der Ablauf aus [Ersten Administrator einrichten](../../README.md#ersten-administrator-einrichten) **einschließlich der Prüfung der Faktoren**. Die Adresse steht in `ADMIN_INITIAL_EMAIL`. Nach dem Eintragen `deploy/ops.sh update` ausführen. Für den Neustart in Schritt 4:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env restart api
```
Danach `ADMIN_INITIAL_EMAIL` leeren und erneut `deploy/ops.sh update` ausführen. Richten Sie **mindestens zwei** Administratoren ein.

## Starten und aktualisieren
Derselbe Befehl startet und aktualisiert. Er baut die Images, **sichert die Protokolle** und erstellt dann geänderte Container neu. Scheitert die Sicherung der Protokolle, ändert er nichts. Vor der API läuft der Schemaschritt; scheitert er, startet die API nicht.

Vor einer Aktualisierung eine Datensicherung erstellen:
```bash
deploy/ops.sh backup
```
```bash
deploy/ops.sh update
```
Wer stattdessen `docker compose … up` direkt aufruft, **verliert die noch nicht gesicherten Protokollzeilen** der neu erstellten Container. Auch mit `update` können Zeilen aus dem kurzen Moment zwischen Sicherung und Neuerstellen fehlen, etwa Meldungen beim Beenden. Eine Aktualisierung ohne Unterbrechung ist nicht zugesichert.

Beim Aktualisieren aus Etappe 2 genügt der Befehl für die Tabellen der Zustellung; die API startet nur, wenn die Datenbank erreichbar ist.

### Datenbank aus einem Stand vor Etappe 4a nachrüsten
Das Konto `app_backup` entsteht nur beim ersten Start einer leeren Datenbank. Bei einer früher angelegten Datenbank **vor dem Aktualisieren** `db_backup_password` anlegen, den Datenbank-Container neu erstellen (die Daten bleiben im Volume) **(ungeprüft in diesem Ablauf)**:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait db
```
Dann das Konto anlegen **(das SQL ist an einer Wegwerf-Datenbank geprüft, der Aufruf über Compose nicht)** und danach aktualisieren. Ohne das Konto scheitert der Schemaschritt.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d appdb <<'SQL'
\set backup `cat /run/secrets/db_backup_password`
CREATE ROLE app_backup LOGIN PASSWORD :'backup';
GRANT CONNECT ON DATABASE appdb TO app_backup;
SQL
```

## Regelmäßige Aufgaben
> **Ohne diese Aufrufe entsteht keine Sicherung, werden Protokolle weder gesichert noch nach Alter gelöscht, und niemand wird alarmiert.** Jeder Exitcode ungleich 0 soll alarmieren, auch wenn schon der Aufruf scheitert.

| Aufgabe | Befehl | Takt |
|---|---|---|
| Protokolle sichern | `deploy/ops.sh logs` | stündlich |
| Protokollsicherung prüfen | `deploy/ops.sh logs-check` | stündlich, zeitversetzt |
| Daten sichern | `deploy/ops.sh backup` | täglich |
| Datensicherung prüfen | `deploy/ops.sh check` | stündlich |
| Zustellung prüfen | `delivery-check` im Container der API | alle 5 Minuten |
| Löschungen prüfen | `account-deletions-check` im Container der API | stündlich |
| Wiederherstellung proben | [Wiederherstellung](#wiederherstellung) auf getrenntem Rechner | regelmäßig, etwa vierteljährlich |
| Ablauf der Zertifikate prüfen | [Zertifikate wechseln](#zertifikate-passwörter-und-schlüssel-wechseln) | monatlich |
| Images und Pakete aktualisieren | neue Stände einspielen, `deploy/ops.sh update` | bei Sicherheitsmeldungen |

Beispiel für cron, Pfad und Benachrichtigung selbst einsetzen **(ungeprüft)**:
```bash
5 * * * *  cd /pfad/zum/repository && deploy/ops.sh logs       || /pfad/zur/eigenen/benachrichtigung
35 * * * * cd /pfad/zum/repository && deploy/ops.sh logs-check || /pfad/zur/eigenen/benachrichtigung
15 2 * * * cd /pfad/zum/repository && deploy/ops.sh backup     || /pfad/zur/eigenen/benachrichtigung
15 * * * * cd /pfad/zum/repository && deploy/ops.sh check      || /pfad/zur/eigenen/benachrichtigung
*/5 * * * * cd /pfad/zum/repository && docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-check || /pfad/zur/eigenen/benachrichtigung
25 * * * * cd /pfad/zum/repository && docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll account-deletions-check || /pfad/zur/eigenen/benachrichtigung
```
Fällt der Server oder cron selbst aus, meldet sich nichts. Dafür braucht es eine Überwachung von außen, die das Ausbleiben bemerkt.

## Alle Befehle
### Auf dem Server
| Befehl | Zweck | Exitcodes |
|---|---|---|
| `deploy/ops.sh backup` | Datenbank und Schlüssel der Anwendung verschlüsselt und signiert sichern; danach Sicherungen älter als `BACKUP_RETENTION_DAYS` (14) löschen | 0 erfolgreich; sonst nicht gesichert oder Altes nicht löschbar |
| `deploy/ops.sh check` | neueste Sicherung prüfen | 0 gültig und höchstens 26 Stunden alt; 1 keine, zu alt, beschädigt, fremd signiert oder aus der Zukunft; 2 nicht prüfbar |
| `deploy/ops.sh restore <Name> [--confirm]` | in eine **leere** Umgebung wiederherstellen; ohne `--confirm` nur prüfen | 0 erfolgreich; sonst abgelehnt oder gescheitert |
| `deploy/ops.sh logs` | neue Protokollzeilen nach `LOG_DIR` sichern; danach Dateien älter als `LOG_RETENTION_DAYS` (14) löschen | 0 erfolgreich; sonst nicht gesichert oder Altes nicht löschbar |
| `deploy/ops.sh logs-check` | prüfen, ob die Protokolle aktuell gesichert sind | 0 letzter Erfolg höchstens 2 Stunden alt; 1 älter, nie oder in der Zukunft; 2 nicht prüfbar |
| `deploy/ops.sh update` | bauen, Protokolle sichern, starten oder aktualisieren | 0 läuft; sonst nicht oder nur teilweise aktualisiert |

### Im Container der API
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-check
```
| Exitcode von `delivery-check` | Bedeutung |
|---|---|
| 0 | nichts zu melden |
| 1 | gescheiterte Nachricht oder Registrierung, oder eine Nachricht ist länger als 15 Minuten offen |
| 2 | Prüfung nicht möglich (Datenbank) |

`delivery-retry` stellt alle gescheiterten Nachrichten erneut zu; sie bekommen wieder 24 Stunden:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-retry
```
`delivery-discard` verwirft Gescheitertes, auch die Vermerke über Registrierungen:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll delivery-discard
```
Ohne Zutun wird Gescheitertes nach 7 Tagen gelöscht, Zugestelltes nach wenigen Minuten. Nachrichten werden bis zu 24 Stunden lang wiederholt; sofort aufgegeben wird nur, wenn der Mailserver Nachricht oder Empfänger endgültig ablehnt ([ADR 0010](../adr/0010-dauerhafte-zustellung.md)). **Grenzen:** Scheitert schon das Speichern einer Nachricht, steht das nur im Protokoll der API („it has been discarded“). Nach einem Abbruch direkt nach dem Versand kann eine Nachricht doppelt ankommen. Offene Registrierungen und Anforderungen wie „Passwort vergessen“ gehen bei einem Neustart verloren.

`sessions-end-all` beendet die Sitzungen **aller** Konten, auch die der Administratoren ([wann](#sicherheitsvorfall)):
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll sessions-end-all
```
Exitcode 0: gewirkt, die Ausgabe nennt die Anzahl der Konten. Exitcode 2: nicht möglich, nichts geändert.

`account-deletions-check` meldet Löschungen, die ausbleiben ([Konten löschen und Datenexport](#konten-löschen-und-datenexport)):
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T api dotnet /app/Api.dll account-deletions-check
```
| Exitcode von `account-deletions-check` | Bedeutung |
|---|---|
| 0 | nichts zu melden; die Ausgabe nennt, wie viele Löschungen vorgemerkt sind |
| 1 | mindestens eine Löschung ist seit mehr als 1 Stunde überfällig; die Ausgabe nennt Anzahl und Alter, **nie** Adresse oder Kennung |
| 2 | Prüfung nicht möglich (Datenbank) |

## Alarme
Bei jedem Alarm zuerst den Zustand ansehen und die Protokolle sichern:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env ps -a
```
```bash
deploy/ops.sh logs
```

### Alarm der Zustellung
1. Ausgabe von `delivery-check` lesen: Art, Anzahl und Alter. Scheitert schon der Aufruf oder endet er mit 2: [Anwendung nicht erreichbar](#anwendung-nicht-erreichbar) oder [Datenbank](#datenbank).
2. Protokoll der API ansehen:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env logs --since 1h api
```
3. Ursache beheben ([Mails kommen nicht an](#mails-kommen-nicht-an)).
4. Gescheiterte Nachrichten mit `delivery-retry` erneut zustellen oder mit `delivery-discard` verwerfen. Gescheiterte Registrierungen lassen sich nur verwerfen; die Personen müssen sich neu registrieren (ihre Adresse ist nicht gespeichert).
5. Gut ist es, wenn `delivery-check` mit 0 endet.

### Alarm der Löschungen
Betrifft `account-deletions-check` mit Exitcode 1 oder 2.
1. Bei 2: [Anwendung nicht erreichbar](#anwendung-nicht-erreichbar) oder [Datenbank](#datenbank).
2. Bei 1: Protokoll der API nach `Löschung` durchsuchen. Es nennt die Kennung des Kontos und die Art des Fehlers, nie die Adresse:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env logs --since 2h api | grep "Löschung"
```
3. **„letzter Administrator“:** Das Konto bleibt erhalten und lässt sich nicht anmelden, weil sonst kein bestätigter, nicht gesperrter Administrator bliebe. Das geht nur über einen Eingriff in der Datenbank. Eine andere Person zum Administrator machen (Verwaltung der Anwendung), danach löscht der Dienst beim nächsten Lauf.
4. **Sonst:** Ursache beheben (Datenbank, Schlüssel). Der Dienst versucht es jede Stunde erneut. Ist die API ausgefallen, holt sie die Löschung kurz nach dem Start nach.
5. Gut ist es, wenn `account-deletions-check` mit 0 endet.

### Alarm der Datensicherung
Betrifft `deploy/ops.sh backup` (Exitcode ungleich 0) und `deploy/ops.sh check` (1 oder 2).
1. Meldung lesen. Bei „nicht beschreibbar“ oder „Prüfung nicht möglich“: Ist `BACKUP_DIR` vorhanden, eingebunden und für den Benutzer 1654 zugänglich? Ist Platz frei?
2. Bei „Datenbank konnte nicht gesichert werden“: Läuft `db`? Passt `db_backup_password` zum Konto `app_backup`?
3. Bei einem Hinweis auf Schlüssel: die genannte Datei in `SECRETS_DIR` prüfen.
4. Bei „nicht vertrauenswürdig“ (Signatur, verändert, Zeitpunkt): **Als möglichen [Sicherheitsvorfall](#sicherheitsvorfall) behandeln.** Die betroffene Sicherung nicht löschen, sondern beiseitelegen.
5. Neu sichern. Gut ist es, wenn `check` mit 0 endet.

### Alarm der Protokollsicherung
Betrifft `deploy/ops.sh logs` und `deploy/ops.sh logs-check`.
1. Meldung lesen. „LOG_DIR …“: Ordner vorhanden, absoluter Pfad, für das ausführende Konto beschreibbar, Platz frei?
2. „nicht vollständig lesen und schreiben“: Antwortet Docker (`docker info`)? Darf das Konto Docker steuern?
3. „überfällig“: Läuft cron? Scheitert `logs` bei Handaufruf?
4. „in der Zukunft“: Uhr des Servers prüfen. Ist sie richtig, hat jemand den Stand verändert: [Sicherheitsvorfall](#sicherheitsvorfall).
5. `deploy/ops.sh logs` ausführen. Zeilen, die Docker noch hält, werden nachgeholt. Gut ist es, wenn `logs-check` mit 0 endet.

## Störungen
### Anwendung nicht erreichbar
1. Zustand ansehen (`ps -a`, siehe oben). Läuft `web`, `api`, `db`? Endete `migrate` mit 0?
2. Antwortet der Eingang mit 502, ist die API nicht erreichbar; sein Fehlerprotokoll nennt das. Weiter mit [API startet nicht](#api-startet-nicht).
3. Antwortet gar nichts: DNS-Name, Firewall, Ports und Zertifikat prüfen.

Von abgelehnten Anfragen außerhalb von `/api/` steht nur der Statuscode im Zugriffsprotokoll des Eingangs.

### API startet nicht
Protokolle von Schemaschritt und API ansehen:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env logs --tail 100 migrate api
```
| Meldung | Bedeutung |
|---|---|
| nennt eine Einstellung | Wert in `deploy/.env` oder Datei in `SECRETS_DIR` fehlt oder ist unzulässig |
| `DataProtection:Certificate` | Zertifikat passt nicht zu den vorhandenen Schlüsseln; frühere Paare gehören in `DataProtection__PreviousCertificates` |
| „Schema konnte nicht aktualisiert werden“ mit `42704` | ein Datenbankkonto fehlt ([nachrüsten](#datenbank-aus-einem-stand-vor-etappe-4a-nachrüsten)) |
| „Schema konnte nicht aktualisiert werden“, Anmeldung gescheitert | Passwort in Datei und Datenbank weichen ab |
| „Die Wiederherstellung ist unvollständig“ | [nach einem Abbruch](#nach-einem-abbruch) |
| „Eine Wiederherstellung ist nicht abgeschlossen“ | `deploy/ops.sh update` ausführen (Schemaschritt) |

### Mails kommen nicht an
Das Protokoll der API nennt den Fehler. Häufig:
- `unable to get certificate CRL`: Sperrliste nicht abrufbar. Adresse und Netzweg prüfen. Die Prüfung ist **nicht abschaltbar**.
- Anmeldung abgelehnt: `SMTP_USER` und `Smtp__Password` prüfen.
- Zertifikat nicht vertraut: `CA_DIR` prüfen.
- Empfänger abgelehnt: Die Nachricht gilt sofort als gescheitert.

Nach der Behebung stellt die Anwendung offene Nachrichten selbst zu; gescheiterte mit `delivery-retry`.

### Datenbank
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env logs --tail 100 db
```
Die Datenbank meldet Fehler knapp: Meldung und Anweisung, ohne `DETAIL`. Ist das Volume beschädigt oder verloren: [Wiederherstellung](#wiederherstellung) **in eine leere Umgebung**. Das beschädigte Volume vorher nicht löschen.

### Datenträger voll
1. Verbrauch ansehen:
```bash
docker system df
```
2. Die Protokolle in Docker sind je Container auf `LOG_MAX_SIZE` × `LOG_MAX_FILES` (20 MB × 5) begrenzt. Prüfen Sie `LOG_DIR`, `BACKUP_DIR` und die Datenbank.
3. **Nicht** `docker volume prune` oder `docker system prune --volumes` verwenden: Das kann Daten löschen.

## Zertifikate, Passwörter und Schlüssel wechseln
Vorher `deploy/ops.sh backup`. Dateien in `SECRETS_DIR` nicht nur im Editor ersetzen, sondern danach die genannten Container **neu erstellen**; ein Neustart allein genügt nicht sicher.

Ablauf eines Zertifikats zeigen:
```bash
openssl x509 -in deploy/secrets/tls.crt -noout -enddate
```

### Zertifikat des Eingangs
`tls.crt` und `tls.key` ersetzen, dann:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait --no-deps --force-recreate web
```

### Zertifikat der Datenbank
`db.crt` und `db.key` ersetzen (Name `db`); bei einer neuen Zertifizierungsstelle auch `db-ca.crt`. Protokolle sichern (`deploy/ops.sh logs`), dann:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait --force-recreate db api
```

### Zertifikat für die Schlüssel der Anwendung
1. Das **bisherige** Zertifikat und seinen Schlüssel hintereinander an `DataProtection__PreviousCertificates` anhängen (zwischen den Blöcken ein Zeilenumbruch).
2. Das neue Paar in `DataProtection__Certificate` und `DataProtection__CertificateKey` schreiben.
3. Protokolle sichern, dann **(ungeprüft in dieser Form; geprüft ist das Neuerstellen aller Container)**:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait --force-recreate api
```
**Frühere Paare dauerhaft behalten.** Der Ablauf der Gültigkeit allein stört nicht.

### Passwort eines Datenbankkontos wechseln
Beispiel für `app_api`:
1. Neues Passwort (nur dieses Wort, ohne Zeilenumbruch) in `db_api_password` schreiben und dasselbe in `ConnectionStrings__appdb` eintragen.
2. Protokolle sichern (`deploy/ops.sh logs`), den Datenbank-Container neu erstellen, damit er die neue Datei sieht:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait --no-deps --force-recreate db
```
3. Das Passwort in der Datenbank ändern; so erscheint es auf keiner Befehlszeile:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d appdb <<'SQL'
\set neu `cat /run/secrets/db_api_password`
ALTER ROLE app_api PASSWORD :'neu';
SQL
```
4. Die API neu erstellen:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env up -d --wait --no-deps --force-recreate api
```

| Konto | Dateien | Rolle in Schritt 3 | Schritt 4 |
|---|---|---|---|
| `app_api` | `db_api_password`, `ConnectionStrings__appdb` | `app_api` | API neu erstellen |
| `app_owner` | `db_owner_password`, `ConnectionStrings__migrate` | `app_owner` | `deploy/ops.sh update` |
| `app_backup` | `db_backup_password` | `app_backup` | `deploy/ops.sh backup` als Probe |
| `postgres` | `postgres_password` | `postgres` | nichts |

In `\set` und `ALTER ROLE` jeweils Datei und Rolle des Kontos einsetzen. Geprüft sind `app_api`, `app_owner` und `app_backup`; `postgres` **(ungeprüft)**.

### Passwort des Mailservers
**(ungeprüft)** Passwort beim Mailserver ändern, `Smtp__Password` ersetzen und die API neu erstellen (Befehl wie in Schritt 4 oben).

### Schlüssel der Datensicherung
**(ungeprüft)**
- **Signierschlüssel:** neues Paar erzeugen, `backup_signing.key` und `backup_signing.pub` ersetzen und sofort sichern. Den **alten öffentlichen Schlüssel aufbewahren:** Für alte Sicherungen gehört er in `restore_signing.pub` (die Datei darf mehrere öffentliche Schlüssel hintereinander enthalten).
- **Verschlüsselungsschlüssel:** neues Paar erzeugen und `backup_encryption.pub` ersetzen. Den **alten privaten Schlüssel behalten**, solange alte Sicherungen gebraucht werden. Wurde er offengelegt, sind alle damit verschlüsselten Sicherungen als lesbar zu betrachten.

## Konten löschen und Datenexport
Inhaber laden ihre Daten selbst herunter und beantragen die Löschung ihres Kontos im Profil.
- **Löschung:** Nach dem Antrag ist das Konto 14 Tage lang nicht nutzbar; die Person kann die Löschung mit dem Link aus der Nachricht und ihrem Passwort widerrufen. Danach prüft die API **stündlich**, was fällig ist, und löscht das Konto endgültig, samt Passkeys, Faktoren und Verlauf der Nachrichten. Eine Abschlussnachricht geht an die bisherige Adresse; die Löschung erfolgt also bis zu eine Stunde nach der Fälligkeit. Noch nicht zugestellte Nachrichten an die Adresse werden vorher entfernt.
- **Ausfall:** Was während eines Ausfalls der API fällig wurde, wird kurz nach dem Start nachgeholt.
- **Letzter Administrator:** Er kann die Löschung nicht beantragen. Stellt sich beim Fälligwerden heraus, dass kein anderer Administrator bleibt, bleibt das Konto bestehen ([Alarm](#alarm-der-löschungen)).
- **Datenexport:** Ein JSON-Download aus dem Profil, ohne Passwort-Hash, Schlüssel und Codes. Er verlangt eine frische, bei Konten mit Passkey oder 2FA starke Anmeldung. Der Betrieb braucht dafür nichts einzurichten.
- **Prüfen:** `account-deletions-check` ([Regelmäßige Aufgaben](#regelmäßige-aufgaben)).

### Löschen und Sicherungen
- **Sicherungen enthalten ein gelöschtes Konto, bis ihre Aufbewahrungsfrist abgelaufen ist** (`BACKUP_RETENTION_DAYS`, 14). Erst dann sind die Daten wirklich weg. Das gilt auch für kopierte Sicherungen: Sie muss der Betrieb selbst nach Frist beseitigen.
- **Nach einer Wiederherstellung** sind Konten wieder da, die nach der Sicherung gelöscht wurden. Ihre Kennungen stehen als `Konto gelöscht: <Kennung>` im Protokoll der API und damit in den gesicherten Protokollen **(ungeprüft: die Suche mit diesen Dateien)**:
```bash
grep -h "Konto gelöscht" /var/lib/app-protokolle/app-logs-*.log
```
- **Es gibt keinen Befehl, der diese Konten erneut löscht.** Der Betrieb muss sie von Hand entfernen oder die Personen bitten, die Löschung erneut zu beantragen. **Das ist eine bekannte Lücke.**
- Die Protokolle nennen Kennungen und Zeitpunkte, aber keine Adressen. Die Kennungen bezeichnen nach der Löschung niemanden mehr; das Admin-Protokoll behält sie ebenfalls.
- Wer eine Datei mit dem Export erhalten hat, besitzt sie. Die Anwendung kann sie nicht zurückholen.

## Sicherheitsvorfall
1. **Protokolle sofort sichern** und den Inhalt von `LOG_DIR` an einen Ort kopieren, den der Angreifer nicht erreicht. Sonst verfallen sie nach 14 Tagen; die Dateien sind **nicht gegen Veränderung geschützt**.
```bash
deploy/ops.sh logs
```
2. **Betroffene Konten sperren** (Verwaltung der Anwendung). Das beendet ihre Sitzungen. Ist unklar, wer betroffen ist, **alle Sitzungen beenden** (`sessions-end-all`, siehe [Alle Befehle](#alle-befehle)):
   - Lesen kann eine beendete Sitzung noch bis zu 1 Minute, ändern nichts mehr.
   - Passwörter, Passkeys und 2FA bleiben. **Wer sie besitzt, meldet sich sofort wieder an;** betroffene Konten deshalb sperren.
   - Früher versendete Links zum Bestätigen und Zurücksetzen verfallen.
   - Es geht **keine E-Mail** an die Betroffenen, und der Aufruf steht **nicht im Admin-Protokoll**. Halten Sie Zeitpunkt und Grund selbst fest.
3. **Administratoren prüfen:** Wer hat die Rolle, welche Passkeys und 2FA gehören wem? Das Admin-Protokoll zeigt Änderungen; die API kann es nur ergänzen, ein Verwalterkonto aber ändern.
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec -T db psql -U postgres -d appdb -c 'SELECT "At", "Action", "ActorId", "TargetId" FROM "AdminAudit" ORDER BY "At" DESC LIMIT 50'
```
4. **Geheimnisse wechseln,** die betroffen sein können ([Wechsel](#zertifikate-passwörter-und-schlüssel-wechseln)).
5. Betroffene informieren; Passwort ändern, Passkeys prüfen, 2FA neu einrichten lassen.
6. Meldepflichten, etwa nach Datenschutzrecht, prüft die dafür verantwortliche Person.

**Notfall beim ersten Administrator** (nur ein fremder Faktor): siehe [README](../../README.md#ersten-administrator-einrichten). Das SQL läuft mit dem Verwalterkonto **(ungeprüft: der interaktive Aufruf)**:
```bash
docker compose -f deploy/compose.yaml --env-file deploy/.env exec db psql -U postgres -d appdb
```

### Was die Anwendung dafür nicht kann
- **Kein Befehl, um alle Passwörter zurückzusetzen.**
- Kein Wechsel der Data-Protection-Schlüssel auf Befehl.
- Kein manipulationssicheres Protokoll außerhalb der Datenbank, keine zentrale Suche, keine eigene Angriffserkennung.

## Wiederherstellung
Eine Sicherung enthält die Datenbank und die Schlüssel der Anwendung ([ADR 0011](../adr/0011-sicherung-und-wiederherstellung.md)).

### Getrennt sichern
Nicht in der Sicherung enthalten und trotzdem nötig: alle Dateien aus `SECRETS_DIR` (vor allem das Zertifikat für die Schlüssel samt allen früheren), `.env`, die Zertifizierungsstelle aus `CA_DIR`, `restore_decryption.key` mit Passwort und `backup_signing.pub`.

### Ablauf
Nur in eine **leere** Umgebung, etwa auf einem neuen Server. Vorhandene Daten werden nie überschrieben.
1. Repository, `SECRETS_DIR`, `.env` und `CA_DIR` aus der getrennten Sicherung zurückspielen; `BACKUP_DIR` auf den Ordner mit der Sicherung setzen, `LOG_DIR` anlegen. Läuft der alte Server noch, anhalten.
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
6. Starten. Der Schemaschritt wartet dabei **gut eine Minute** und macht dann alle Sitzungen, gemerkten Geräte und früher versendeten Links ungültig und verwirft gespeicherte Nachrichten. Erst danach nimmt die API Anfragen an.
```bash
deploy/ops.sh update
```
7. `RESTORE_DIR` aus `.env` entfernen und den Ordner samt privatem Schlüssel vom Server löschen.

### Nach einem Abbruch
Das Ziel ist unbrauchbar; die Anwendung startet nicht, und ein zweiter Versuch wird abgelehnt. Das **neue** Ziel samt Volumes neu anlegen und bei Schritt 4 beginnen **(ungeprüft: der folgende Befehl mit diesen Optionen)**.
> **Achtung:** Er löscht Datenbank und Schlüssel dieses Compose-Projekts unwiderruflich. Nur auf dem neuen, noch leeren Ziel ausführen, **niemals** auf dem laufenden Betrieb.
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
- [ ] Regelmäßige Aufgaben wieder einrichten und eine neue Sicherung erstellen.

### Probe und Grenzen
**Die Wiederherstellung regelmäßig auf einem getrennten Rechner proben.** `check` kann nicht belegen, dass sich eine Sicherung entschlüsseln lässt, denn dem Server fehlt der private Schlüssel.
- Höchstens 24 Stunden Datenverlust gilt nur bei täglichem, erfolgreichem Aufruf. Die Dauer einer Wiederherstellung ist nicht zugesichert.
- Wer den Server beherrscht, kann gültig signierte Sicherungen erzeugen.
- Wer in den Zielordner schreiben kann, kann Sicherungen löschen oder ältere, echte übrig lassen. Dagegen helfen nur Kopien außerhalb seiner Reichweite.
- Gelöschte Konten stehen bis zum Ende der Aufbewahrungsfrist in Sicherungen.
- Vermerke über benutzte Einmalcodes und Passkey-Anfragen seit der Sicherung fehlen nach der Wiederherstellung.

## Protokolle und Datenschutz
### Ablage und Fristen
- Docker hält je Container höchstens `LOG_MAX_SIZE` × `LOG_MAX_FILES` (20 MB × 5). Ältere Zeilen verwirft es. Wie weit das unter Last reicht, ist nicht gemessen.
- `deploy/ops.sh logs` schreibt die neuen Zeilen von `db`, `migrate`, `api` und `web` in Dateien `app-logs-….log` in `LOG_DIR`, lesbar nur für das ausführende Konto. Dateien, die älter als `LOG_RETENTION_DAYS` (14) sind, werden nach einem erfolgreichen Lauf gelöscht. Maßgeblich ist der Zeitpunkt der Sicherung; eine Zeile kann um den Abstand zwischen zwei Läufen älter sein.
- Die Ausgaben von `deploy/ops.sh` selbst stehen nicht darin.

Suchen, zum Beispiel nach Fehlern **(ungeprüft)**:
```bash
grep -h "ERROR" /var/lib/app-protokolle/app-logs-*.log
```

### Was darin steht
- **Personenbezogene Daten:** IP-Adressen der Besucher, Browserkennungen (Zugriffsprotokoll des Eingangs) und bei der Verwaltung die interne Konto-ID in der Adresse (Eingang und API). Ob Daten und Frist rechtlich passen, muss der Betrieb beurteilen.
- Der Eingang protokolliert von jeder Adresse nur den Pfad, keinen Referer. Außerhalb von `/api/` stehen in seinem Fehlerprotokoll nur kritische Meldungen.
- Die Datenbank meldet Fehler ohne `DETAIL`. **Manche Meldungen nennen einen Wert trotzdem,** etwa bei einer ungültigen Eingabe. Von Hand ausgeführtes SQL steht bei einem Fehler **mit seinen Werten** im Protokoll.
- In den Tests standen keine Passwörter, Codes, Tokens, Schlüssel oder Cookies darin. Das belegt die getesteten Abläufe, nicht jeden denkbaren Fall.

### Grenzen
- Nach einem Absturz, nach einem Neuerstellen ohne `deploy/ops.sh update` oder wenn Docker wegen der Größengrenze Zeilen verwirft, **fehlen Zeilen, ohne dass etwas darauf hinweist.**
- An den Übergängen zwischen zwei Läufen kommen Zeilen doppelt vor.
- Die 14 Tage gelten nur, solange `deploy/ops.sh logs` erfolgreich läuft.
- Wer das ausführende Konto, ein Verwalterkonto oder den Server beherrscht, kann die Dateien lesen, ändern und löschen. Für Kopien, ihren Schutz und ihre Frist ist der Betrieb verantwortlich.

### Protokolle aus früheren Ständen
Wurde ein früherer Stand betrieben, enthalten seine Protokolle möglicherweise **Tokens aus den Links** (Eingang, vor dem 2026-11-28) und **E-Mail-Adressen** (Datenbank). Beim Aktualisieren verschwinden die von Docker gehaltenen Protokolle neu erstellter Container. Weil `deploy/ops.sh update` sie **vorher sichert, stehen sie dann in `LOG_DIR`:** Diese erste Datei sowie alle weitergeleiteten oder anderswo gesicherten Kopien als vertraulich behandeln und löschen. Wer die Protokolle des Eingangs lesen konnte, konnte noch gültige, unbenutzte Links verwenden.
