# Change: Lauffähig im Zielbetrieb (Produktionsreife, Etappe 1)

> **Status:** archived (abgenommen am 2026-11-27; Requirements in [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-11-27-production-runtime.openspec.md`
> Baut auf `account-authentication.openspec.md` auf. Offene Punkte: `docs/security/production-checklist.md`.

## 1. Proposal (Why & What)
- **Why:** Die Anwendung läuft nur in der lokalen Entwicklung. Es gibt keine Container, keinen Weg für Schemaänderungen im Betrieb, keine Anmeldung am Mailserver und keine Einrichtung für den Betrieb hinter einem Eingang.
- **What Changes:**
  - Anbieterneutraler Betrieb in Containern: Eingang mit HTTPS (liefert die Oberfläche und leitet an die API weiter), API, PostgreSQL und ein einmaliger Schritt für das Datenbankschema
  - Prüfung der Einstellungen beim Start
  - richtige Besucheradresse hinter dem Eingang
  - Gesundheitsprüfungen im Betrieb, nur intern
  - E-Mail-Versand über den eigenen Mailserver, verschlüsselt, auf Wunsch mit Anmeldung
  - ein Skript, das alles lokal prüft
- **Impact:** Infrastructure (Mail), Api (Start, Eingang, Gesundheit), neue Dateien für den Betrieb. Keine Änderung an Domain, Oberfläche oder Datenbankschema.
- **Entscheidungen des Product Owners (2026-11-27):** Hosting noch offen; Betrieb nur im internen Netz; eigener Mailserver; Repository und Tests vorerst nur lokal.

**Vom Product Owner mit der Zustimmung zum Plan bestätigt (2026-11-27):**
- Die Anwendung bekommt einen **internen DNS-Namen**. Passkeys funktionieren nicht mit einer IP-Adresse.
- Zertifikat und Schlüssel für diesen Namen stellt der Betrieb als Dateien bereit (etwa von einer internen Zertifizierungsstelle), und alle Geräte vertrauen der ausstellenden Stelle.
- Der Mailserver kann **TLS** (STARTTLS oder durchgehend). Unverschlüsselten Versand gibt es außerhalb der Entwicklung nicht.

**Während der Umsetzung entschieden (2026-11-27):** Die Prüfung auf Widerruf bleibt eingeschaltet („Mit Sperrliste“). Die Betriebstests zeigten, dass ohne abrufbare Sperrliste keine Nachricht versendet wird. Die ausstellende Zertifizierungsstelle MUSS deshalb für das Zertifikat des Mailservers und jedes Zwischenzertifikat eine Sperrliste **per HTTP** anbieten, die aus dem API-Container erreichbar ist, und die Adresse im Zertifikat nennen (CRL Distribution Point). Ob die Zertifizierungsstelle des Betriebs das erfüllt, ist noch nicht geprüft.

**Nicht enthalten (spätere Etappen):** verschlüsselte Data-Protection-Schlüssel, Content-Security-Policy und HSTS der Oberfläche, Container-Härtung, eingeschränkte Datenbankrechte, verschlüsselte Datenbankverbindung (Etappe 2); dauerhafte Zustellung von E-Mails und Alarme (Etappe 3); Sicherung und Wiederherstellung, Aufbewahrung der Logs, Betriebshandbuch, Lasttest (Etappe 4). Außerdem: CI, ein Deployment auf einen echten Server, anbieterspezifische Dienste, Kubernetes.

**Nach dieser Etappe ist die Anwendung noch nicht produktionsreif.**

## 2. User Stories
- Als Betrieb möchte ich die Anwendung mit einer Konfiguration starten, damit sie auf einem Server im internen Netz läuft.
- Als Betrieb möchte ich beim Start klar erfahren, welche Einstellung fehlt oder falsch ist.
- Als Benutzer möchte ich Nachrichten der Anwendung auch im Betrieb erhalten.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Betrieb in Containern
Das System SHALL sich als Zusammenstellung von Containern betreiben lassen: Eingang, API, Datenbank und ein einmaliger Schritt für das Schema. Von außen MUST nur der Eingang erreichbar sein. Er MUST die Oberfläche und die API unter derselben Adresse über HTTPS mit mindestens TLS 1.2 ausliefern und Anfragen ohne Verschlüsselung auf HTTPS umleiten. Zertifikate und Geheimnisse MUST NOT in Images oder im Repository liegen; Geheimnisse MUST als Dateien bereitgestellt werden. Konten, 2FA und Passkeys MUST einen Neustart und neu erstellte Container überstehen.

##### Scenario: Anwendung im Zielbetrieb starten
- **GIVEN** vollständige Einstellungen, Zertifikat und Mailserver
- **WHEN** der Betrieb die Anwendung startet
- **THEN** ist die Oberfläche über HTTPS erreichbar
- **AND** ein Konto lässt sich anlegen, bestätigen und anmelden

##### Scenario: Von außen ist nur der Eingang erreichbar
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** sind API, Datenbank und Gesundheitsprüfungen von außen nicht erreichbar

##### Scenario: Anfrage ohne Verschlüsselung
- **WHEN** jemand die Anwendung ohne HTTPS aufruft
- **THEN** wird auf HTTPS umgeleitet

##### Scenario: Daten überstehen neu erstellte Container
- **GIVEN** ein Konto mit aktiver 2FA im Zielbetrieb
- **WHEN** die Container entfernt und neu erstellt werden
- **THEN** kann sich der Inhaber mit demselben zweiten Faktor anmelden

#### Requirement: Datenbankschema als eigener Schritt
Das System SHALL Änderungen am Datenbankschema in einem eigenen Schritt anwenden, bevor die API Anfragen annimmt. Scheitert er, MUST die API NOT starten. Ein erneuter Lauf ohne Änderungen MUST ohne Wirkung gelingen. Die API MUST außerhalb der Entwicklung beim Start NOT selbst das Schema ändern.

##### Scenario: Schema vor dem ersten Start anlegen
- **GIVEN** eine leere Datenbank
- **WHEN** der Betrieb die Anwendung startet
- **THEN** wird zuerst das Schema angelegt und danach nimmt die API Anfragen an

##### Scenario: Aktualisierung des Schemas scheitert
- **GIVEN** der Schemaschritt kann die Datenbank nicht ändern
- **WHEN** der Betrieb die Anwendung startet
- **THEN** endet der Schritt mit einem Fehler
- **AND** die API wird nicht gestartet

#### Requirement: Prüfung der Einstellungen beim Start
Das System SHALL außerhalb der Entwicklung beim Start seine Einstellungen prüfen und bei fehlenden oder unzulässigen Werten nicht starten. Pflicht sind die öffentliche Adresse (HTTPS), die Passkey-Domain, die erlaubten Hostnamen, die Datenbankverbindung, der Mailserver, die Absenderadresse, die Ablage der Data-Protection-Schlüssel und der vertrauenswürdige Eingang. Die öffentliche Adresse MUST NOT eine IP-Adresse sein. Die Passkey-Domain MUST dem Hostnamen der öffentlichen Adresse oder einer übergeordneten Domain davon entsprechen. Die Meldung MUST die betroffene Einstellung nennen und MUST NOT Werte von Geheimnissen enthalten.

##### Scenario: Pflichteinstellung fehlt
- **GIVEN** eine Pflichteinstellung fehlt
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht
- **AND** die Meldung nennt die Einstellung ohne Geheimnisse

##### Scenario: IP-Adresse als öffentliche Adresse
- **GIVEN** die öffentliche Adresse ist eine IP-Adresse
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht

##### Scenario: Passkey-Domain passt nicht zur Adresse
- **GIVEN** die Passkey-Domain gehört nicht zum Hostnamen der öffentlichen Adresse
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht

#### Requirement: Besucheradresse hinter dem Eingang
Das System SHALL für Begrenzungen die Adresse der Besucher verwenden, die der Eingang weitergibt. Angaben zur Besucheradresse MUST nur vom konfigurierten Eingang übernommen werden. Von Besuchern selbst mitgeschickte Angaben MUST wirkungslos sein.

##### Scenario: Begrenzung gilt je Besucher
- **GIVEN** ein Besucher hat sein Anfragekontingent ausgeschöpft
- **WHEN** ein anderer Besucher über denselben Eingang anfragt
- **THEN** wird dessen Anfrage angenommen

##### Scenario: Selbst angegebene Besucheradresse
- **GIVEN** ein Besucher hat sein Anfragekontingent ausgeschöpft
- **WHEN** er eine andere Besucheradresse mitschickt
- **THEN** bleibt er begrenzt

#### Requirement: Gesundheitsprüfung im Betrieb
Das System SHALL im Betrieb intern prüfbar machen, ob die API läuft und ob sie ihre Datenbank erreicht. Die Prüfungen MUST NOT über den Eingang erreichbar sein und MUST NOT Einzelheiten über Fehler oder Einstellungen ausliefern.

##### Scenario: Datenbank ist nicht erreichbar
- **GIVEN** die laufende Anwendung im Zielbetrieb
- **WHEN** die Datenbank ausfällt
- **THEN** meldet die Prüfung die API als nicht bereit, aber noch lebendig
- **AND** die Antwort nennt keine Einzelheiten

#### Requirement: Versand über den eigenen Mailserver
Das System SHALL Nachrichten außerhalb der Entwicklung ausschließlich verschlüsselt versenden, wahlweise mit STARTTLS (Standard) oder durchgehendem TLS, und das Zertifikat des Mailservers prüfen, einschließlich eines Widerrufs über die Sperrliste. Ist ein Zertifikat widerrufen oder seine Sperrliste nicht abrufbar, MUST NOT versendet werden. Die Anmeldung am Mailserver ist optional; Benutzername und Passwort MUST gemeinsam angegeben werden. Zugangsdaten MUST NOT in Logs erscheinen.

##### Scenario: Versand mit Anmeldung am Mailserver
- **GIVEN** ein Mailserver, der Verschlüsselung und Anmeldung verlangt
- **WHEN** die Anwendung eine Nachricht versendet
- **THEN** kommt sie an

##### Scenario: Mailserver ohne Verschlüsselung
- **GIVEN** ein Mailserver ohne Verschlüsselung
- **WHEN** die Anwendung außerhalb der Entwicklung eine Nachricht versenden will
- **THEN** wird nichts unverschlüsselt übertragen
- **AND** der Fehler steht im Log

##### Scenario: Widerrufenes Zertifikat des Mailservers
- **GIVEN** das Zertifikat des Mailservers ist widerrufen
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird nichts versendet
- **AND** der Fehler steht im Log

##### Scenario: Sperrliste ist nicht abrufbar
- **GIVEN** die Sperrliste zum Zertifikat des Mailservers ist nicht abrufbar
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird nichts versendet
- **AND** der Fehler steht im Log

##### Scenario: Falsche Zugangsdaten zum Mailserver
- **GIVEN** falsche Zugangsdaten zum Mailserver
- **WHEN** die Anwendung eine Nachricht versenden will
- **THEN** wird sie nicht versendet
- **AND** das Log nennt den Fehler ohne Passwort

##### Scenario: Unvollständige Zugangsdaten zum Mailserver
- **GIVEN** nur ein Benutzername oder nur ein Passwort ist angegeben
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht

### MODIFIED Requirements
Keine.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
Keine.

## 5. API & Backend Requirements
- Keine neuen fachlichen Endpoints. Die Beschreibung der API bleibt auf die Entwicklung beschränkt.

## 7. Design (Technischer Ansatz)
- **Eingang:** nginx ohne Root-Rechte. Er liefert den Angular-Build aus, beendet TLS, leitet `/api` weiter und **überschreibt** die Angaben zur Besucheradresse, statt sie anzuhängen.
- **API:** .NET-11-Image, intern per HTTP, nur im Netz der Container. `ForwardedHeaders` mit genau dem Eingang als vertrauenswürdiger Quelle.
- **Schema:** dasselbe API-Image mit einem eigenen Startbefehl, der nur die Migrationen anwendet und endet. Die API startet erst nach dessen Erfolg.
- **Zusammenstellung:** eine Docker-Compose-Datei im Ordner `deploy/` mit Beispieldatei für die Einstellungen ohne echte Werte; Geheimnisse als Dateien (`/run/secrets`). Eigene Volumes für Datenbank und Data-Protection-Schlüssel, mit anderen Namen als in der Entwicklung.
- **Interne Zertifizierungsstelle:** Ihr Zertifikat lässt sich der API mitgeben, damit sie dem Mailserver vertraut. Die Zertifikatsprüfung wird nicht abschaltbar. Sperrlisten lädt .NET unter Linux nur per HTTP von der Adresse im Zertifikat.
- **Gesundheit:** eigener interner Zugang, den der Eingang nicht weiterleitet.
- **Prüfung lokal:** Tests unter `Tests/` starten die Zusammenstellung mit einer Wegwerf-Zertifizierungsstelle und einem Test-Mailserver mit TLS und Anmeldung. Ein Skript führt Build, alle Tests und diese Betriebsprüfung aus.
- **Aspire** bleibt unverändert für die lokale Entwicklung.
- **Verworfen:** Azure-spezifische Dienste (Hosting noch offen), Oberfläche aus der API ausliefern (vermischt Aufgaben), Migration beim Start der API (Fehler träfen den laufenden Dienst, mehrere Instanzen kämen sich in die Quere).

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-27-16-production-runtime.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Keine Geheimnisse in Images, Repository oder Logs.
- [x] Das lokale Prüfskript läuft vollständig grün.
- [x] README mit Anleitung zum Start im Zielbetrieb; Checkliste für den Produktivbetrieb aktualisiert.
- [x] Die lokale Entwicklung mit `aspire start` funktioniert unverändert, vorhandene lokale Daten bleiben erhalten.
- [x] Abnahme durch den User, danach Archivierung.
