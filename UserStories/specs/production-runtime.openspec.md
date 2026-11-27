# Capability: production-runtime

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quellen: [production-runtime](../archive/2026-11-27-production-runtime.openspec.md) und [production-hardening](../archive/2026-11-27-production-hardening.openspec.md), beide abgenommen am 2026-11-27.
> Das sind die Etappen 1 und 2 der Produktionsreife. **Die Anwendung ist damit noch nicht produktionsreif** ([Checkliste](../../docs/security/production-checklist.md)). Entwurf: [ADR 0008](../../docs/adr/0008-zielbetrieb-mit-compose.md), [ADR 0009](../../docs/adr/0009-haertung-des-zielbetriebs.md).

## Voraussetzungen des Betriebs
- Interner DNS-Name (keine IP-Adresse), Zertifikat und Schlüssel dafür als Dateien; alle Geräte vertrauen der ausstellenden Stelle.
- Der Mailserver kann TLS. Für sein Zertifikat und jedes Zwischenzertifikat nennt die Zertifizierungsstelle eine Sperrliste **per HTTP**, die aus dem API-Container erreichbar ist.
- Ein Zertifikat samt Schlüssel nur zum Verschlüsseln der Data-Protection-Schlüssel (selbstsigniert genügt). Es wird getrennt gesichert; frühere Zertifikate bleiben dauerhaft erhalten.
- Ein Zertifikat samt Schlüssel für die Datenbank und das Zertifikat der ausstellenden Stelle.

## Grenzen
- Der Schutz des Admin-Protokolls richtet sich gegen Zugriffe mit den Rechten der API. Wer den Server oder das Verwalterkonto der Datenbank beherrscht, kann es weiterhin ändern.
- Die Verbindung zwischen Eingang und API bleibt im Netz der Container unverschlüsselt.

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
Das System SHALL außerhalb der Entwicklung beim Start seine Einstellungen prüfen und bei fehlenden oder unzulässigen Werten nicht starten. Pflicht sind die öffentliche Adresse (HTTPS), die Passkey-Domain, die erlaubten Hostnamen, die Datenbankverbindung, der Mailserver, die Absenderadresse, die Ablage der Data-Protection-Schlüssel, das Zertifikat samt privatem Schlüssel zu ihrer Verschlüsselung und der vertrauenswürdige Eingang. Die Datenbankverbindung MUST Verschlüsselung mit Prüfung von Zertifikat und Namen verlangen. Die öffentliche Adresse MUST NOT eine IP-Adresse sein. Die Passkey-Domain MUST dem Hostnamen der öffentlichen Adresse oder einer übergeordneten Domain davon entsprechen. Die Meldung MUST die betroffene Einstellung nennen und MUST NOT Werte von Geheimnissen enthalten.

##### Scenario: Pflichteinstellung fehlt
- GIVEN eine Pflichteinstellung fehlt
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht
- AND die Meldung nennt die Einstellung ohne Geheimnisse

##### Scenario: IP-Adresse als öffentliche Adresse
- GIVEN die öffentliche Adresse ist eine IP-Adresse
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht

##### Scenario: Passkey-Domain passt nicht zur Adresse
- GIVEN die Passkey-Domain gehört nicht zum Hostnamen der öffentlichen Adresse
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht

##### Scenario: Datenbankverbindung ohne Prüfung
- GIVEN die Datenbankverbindung verlangt keine Verschlüsselung mit Prüfung von Zertifikat und Namen
- WHEN die API außerhalb der Entwicklung startet
- THEN startet sie nicht
- AND die Meldung nennt die Einstellung ohne Zugangsdaten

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

#### Requirement: Verschlüsselte Data-Protection-Schlüssel
Das System SHALL außerhalb der Entwicklung seine Data-Protection-Schlüssel mit einem Zertifikat des Betriebs verschlüsselt ablegen. Zertifikat und privater Schlüssel MUST als Dateien bereitgestellt werden und MUST NOT im Volume der Data-Protection-Schlüssel, in Images oder im Repository liegen. Ein Wechsel des Zertifikats MUST möglich sein, ohne dass vorhandene Daten unlesbar werden: Frühere Zertifikate lassen sich zum Entschlüsseln zusätzlich angeben. Der Ablauf der Gültigkeit allein MUST NOT vorhandene Daten unlesbar machen. Passt kein angegebenes Zertifikat zu den vorhandenen Schlüsseln, MUST die API NOT starten, statt unbemerkt neue Schlüssel zu verwenden.

##### Scenario: Schlüssel liegen verschlüsselt vor
- **WHEN** die Anwendung im Zielbetrieb einen Data-Protection-Schlüssel anlegt
- **THEN** steht sein geheimer Teil nur verschlüsselt in der Ablage

##### Scenario: Zertifikat wechseln
- **GIVEN** ein Konto mit aktiver 2FA im Zielbetrieb
- **WHEN** der Betrieb ein neues Zertifikat einsetzt, das bisherige zusätzlich angibt und die Container neu erstellt
- **THEN** kann sich der Inhaber mit demselben zweiten Faktor anmelden

##### Scenario: Passendes Zertifikat fehlt
- **GIVEN** vorhandene Schlüssel und nur ein Zertifikat, das nicht zu ihnen passt
- **WHEN** die API startet
- **THEN** startet sie nicht
- **AND** die Meldung nennt die betroffene Einstellung ohne Geheimnisse

#### Requirement: Sicherheitsheader der Oberfläche
Der Eingang SHALL jede Antwort für den Namen der Anwendung über HTTPS, auch Fehlerantworten, mit diesen Schutzangaben ausliefern: HSTS (ein Jahr, ohne Subdomains und Preload), `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` und eine Content-Security-Policy. Jeder dieser Header MUST je Antwort genau einmal vorkommen. Die Richtlinie für die Oberfläche MUST Skripte nur aus eigenen Dateien zulassen (keine Inline-Skripte, kein `eval`), Stile nur aus eigenen Dateien oder mit einem je Antwort neu und zufällig erzeugten Kennwert (Nonce), Verbindungen nur zur eigenen Adresse, Bilder nur von der eigenen Adresse oder eingebettet als `data:`, und MUST das Einbetten in Seiten, Plug-ins, eine fremde Basisadresse und fremde Formularziele verbieten. `unsafe-inline` und `unsafe-eval` MUST NOT vorkommen. Die Oberfläche MUST unter dieser Richtlinie ohne Verstöße und mit unverändertem Aussehen funktionieren. Antworten der API behalten ihre strengere Richtlinie.

##### Scenario: Antworten tragen die Schutzangaben
- **WHEN** jemand eine Seite, eine Datei, die API oder eine nicht vorhandene Datei über HTTPS abruft
- **THEN** trägt jede Antwort jede Schutzangabe genau einmal

##### Scenario: Oberfläche funktioniert unter der Richtlinie
- **GIVEN** der ausgelieferte Build im Zielbetrieb
- **WHEN** eine Person im Browser die Seiten in beiden Sprachen und allen Themes bedient, einschließlich Einrichtung von 2FA mit QR-Code, Passkey-Anmeldung und Verwaltung
- **THEN** meldet der Browser keinen Verstoß gegen die Richtlinie
- **AND** die Oberfläche ist gestaltet wie in der Entwicklung

##### Scenario: Eingeschleustes Skript
- **GIVEN** eine geöffnete Seite im Zielbetrieb
- **WHEN** ein Inline-Skript in die Seite eingefügt wird
- **THEN** führt der Browser es nicht aus

##### Scenario: Einbetten in eine fremde Seite
- **WHEN** eine fremde Seite die Anwendung in einem Rahmen anzeigen will
- **THEN** zeigt der Browser sie nicht an

#### Requirement: Eingeschränkte Datenbankkonten
Das System SHALL für den Zielbetrieb getrennte Datenbankkonten verwenden. Die API MUST ein Konto ohne Verwalterrechte benutzen, das weder das Schema ändern noch Konten oder Rechte der Datenbank verwalten kann und beim Admin-Protokoll nur anfügen und lesen darf. Der Schemaschritt MUST ein davon getrenntes Konto benutzen, dem das Schema gehört. Das Verwalterkonto der Datenbank MUST NOT an API oder Schemaschritt weitergegeben werden. Die Rechte MUST nach jedem Schemaschritt auch für neu angelegte Tabellen stimmen; ein erneuter Lauf MUST ohne Wirkung gelingen. Für neue Tabellen MUST NOT stillschweigend mehr Rechte gelten als Lesen, Anfügen, Ändern und Löschen.

##### Scenario: API kann das Schema nicht ändern
- **WHEN** mit den Zugangsdaten der API eine Tabelle angelegt, geändert oder gelöscht oder ein Datenbankkonto angelegt werden soll
- **THEN** lehnt die Datenbank das ab

##### Scenario: Admin-Protokoll lässt sich nur ergänzen
- **GIVEN** ein Eintrag im Admin-Protokoll
- **WHEN** er mit den Zugangsdaten der API geändert oder gelöscht oder das Protokoll geleert werden soll
- **THEN** lehnt die Datenbank das ab
- **AND** die Anwendung kann weiterhin Einträge anfügen

##### Scenario: Anwendung arbeitet mit eingeschränkten Rechten
- **GIVEN** der Zielbetrieb mit den getrennten Konten
- **WHEN** Personen sich registrieren, anmelden, ihre Faktoren verwalten und die Verwaltung benutzen
- **THEN** gelingen die Abläufe

#### Requirement: Verschlüsselte Datenbankverbindung
Das System SHALL außerhalb der Entwicklung die Datenbank nur verschlüsselt ansprechen und dabei das Zertifikat samt Namen gegen eine vom Betrieb angegebene Zertifizierungsstelle prüfen. Das gilt für API und Schemaschritt. Die Datenbank im Zielbetrieb MUST unverschlüsselte Verbindungen über das Netz ablehnen. Eine Verbindungseinstellung ohne diese Prüfung MUST den Start verhindern. Die Prüfung MUST NOT abschaltbar sein.

##### Scenario: Verbindung ist verschlüsselt
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** sind ihre Verbindungen zur Datenbank verschlüsselt

##### Scenario: Unverschlüsselte Verbindung
- **WHEN** jemand die Datenbank über das Netz ohne Verschlüsselung anspricht
- **THEN** lehnt sie die Verbindung ab

##### Scenario: Fremdes Zertifikat der Datenbank
- **GIVEN** das Zertifikat der Datenbank stammt nicht von der angegebenen Zertifizierungsstelle
- **WHEN** der Betrieb die Anwendung startet
- **THEN** scheitert der Schemaschritt
- **AND** die API wird nicht gestartet

#### Requirement: Eingeschränkte Container
Die Container der Zusammenstellung SHALL nur die Rechte haben, die sie brauchen: Ihre Dienste MUST NOT als Root laufen, zusätzliche Rechte MUST NOT erlangt werden können, nicht benötigte Rechte des Betriebssystems (Linux Capabilities) MUST entzogen sein, und das Dateisystem MUST bis auf ausdrücklich benannte Orte für Daten und flüchtige Dateien nur lesbar sein. Für jeden Container MUST eine Grenze für Arbeitsspeicher und Prozesse gelten; der Betrieb kann sie anpassen. Ist für einen Dienst eine Ausnahme unvermeidbar, MUST sie mit Begründung dokumentiert sein.

##### Scenario: Container laufen eingeschränkt
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** läuft kein Dienst als Root, hat nur die dokumentierten Rechte und kann sein Programm nicht verändern
- **AND** für jeden Container gelten Grenzen für Arbeitsspeicher und Prozesse
