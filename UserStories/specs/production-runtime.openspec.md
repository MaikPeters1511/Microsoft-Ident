# Capability: production-runtime

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quelle: [production-runtime](../archive/2026-11-27-production-runtime.openspec.md), abgenommen am 2026-11-27.
> Das ist Etappe 1 der Produktionsreife. **Die Anwendung ist damit noch nicht produktionsreif** ([Checkliste](../../docs/security/production-checklist.md)). Entwurf: [ADR 0008](../../docs/adr/0008-zielbetrieb-mit-compose.md).

## Voraussetzungen des Betriebs
- Interner DNS-Name (keine IP-Adresse), Zertifikat und Schlüssel dafür als Dateien; alle Geräte vertrauen der ausstellenden Stelle.
- Der Mailserver kann TLS. Für sein Zertifikat und jedes Zwischenzertifikat nennt die Zertifizierungsstelle eine Sperrliste **per HTTP**, die aus dem API-Container erreichbar ist.

## Requirements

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
