# Change: Härtung des Zielbetriebs (Produktionsreife, Etappe 2)

> **Status:** archived (abgenommen am 2026-11-27; Requirements in [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-11-27-production-hardening.openspec.md`
> Baut auf [production-runtime](../specs/production-runtime.openspec.md) auf. Offene Punkte: `docs/security/production-checklist.md`.

## 1. Proposal (Why & What)
- **Why:** Der Zielbetrieb läuft, schützt sich aber nur teilweise:
  - Die Data-Protection-Schlüssel liegen unverschlüsselt im Volume. Wer es zusammen mit der Datenbank liest, kann die 2FA-Geheimnisse entschlüsseln.
  - Die ausgelieferte Oberfläche hat keine Content-Security-Policy, kein HSTS und keine weiteren Sicherheitsheader.
  - API und Schemaschritt arbeiten mit dem Verwalterkonto der Datenbank. Die API kann das Schema ändern und das Admin-Protokoll umschreiben.
  - Die Verbindung zur Datenbank ist nicht verschlüsselt.
  - Die Container haben mehr Rechte, als sie brauchen, und keine Ressourcengrenzen.
- **What Changes:** Schlüssel mit einem Zertifikat des Betriebs verschlüsseln, Sicherheitsheader am Eingang, getrennte Datenbankkonten, verschlüsselte und geprüfte Datenbankverbindung, eingeschränkte Container.
- **Impact:** Api (Start, Prüfung der Einstellungen, Schemaschritt), Infrastructure (Data Protection), Frontend nur beim Build und so weit, wie die Content-Security-Policy es verlangt, Dateien für den Betrieb und die Betriebstests. Keine Änderung an Domain, fachlichen Abläufen oder Aussehen.

**Annahmen (mit der Zustimmung zum Plan bestätigt):**
- Die Zusammenstellung ist **noch nirgends mit echten Daten installiert**. Deshalb gibt es keinen Umzug vorhandener Schlüssel, Datenbanken oder Zugangsdaten.
- Der Betrieb kann zwei weitere Zertifikate mit Schlüssel als Dateien bereitstellen: eines nur zum Verschlüsseln der Data-Protection-Schlüssel (selbstsigniert genügt) und eines für die Datenbank (aus einer Zertifizierungsstelle, deren Zertifikat die Anwendung bekommt).
- **HSTS** gilt ein Jahr und nur für den Namen der Anwendung, ohne Subdomains und ohne Preload-Liste. Browser verweigern in dieser Zeit für den Namen jede Verbindung ohne gültiges Zertifikat.
- Der Schutz des Admin-Protokolls richtet sich gegen Zugriffe **mit den Rechten der API**. Wer den Server oder das Verwalterkonto der Datenbank beherrscht, kann das Protokoll weiterhin ändern.

**Nicht enthalten:** dauerhafte Zustellung von E-Mails und Alarme (Etappe 3); Sicherung und Wiederherstellung, Aufbewahrung der Logs, Betriebshandbuch, Lasttest (Etappe 4); ein manipulationssicheres Protokoll außerhalb der Datenbank; Schlüsselspeicher eines Anbieters oder Hardware-Sicherheitsmodul; Trusted Types und weitere Browser-Richtlinien; verschlüsselte Volumes; die Verbindung zwischen Eingang und API (bleibt im Netz der Container unverschlüsselt); engere Dateirechte der bereitgestellten Geheimnisse.

**Nach dieser Etappe ist die Anwendung noch nicht produktionsreif.**

## 2. User Stories
- Als Kontoinhaber möchte ich, dass kopierte Daten allein nicht reichen, um meinen zweiten Faktor nachzubilden.
- Als Benutzer möchte ich, dass die Oberfläche fremde Skripte nicht ausführt und nicht in fremde Seiten eingebettet werden kann.
- Als Betrieb möchte ich, dass eine übernommene API möglichst wenig verändern kann.

## 3. Requirements (Delta)

### ADDED Requirements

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

### MODIFIED Requirements

#### Requirement: Prüfung der Einstellungen beim Start
Das System SHALL außerhalb der Entwicklung beim Start seine Einstellungen prüfen und bei fehlenden oder unzulässigen Werten nicht starten. Pflicht sind die öffentliche Adresse (HTTPS), die Passkey-Domain, die erlaubten Hostnamen, die Datenbankverbindung, der Mailserver, die Absenderadresse, die Ablage der Data-Protection-Schlüssel, **das Zertifikat samt privatem Schlüssel zu ihrer Verschlüsselung** und der vertrauenswürdige Eingang. **Die Datenbankverbindung MUST Verschlüsselung mit Prüfung von Zertifikat und Namen verlangen.** Die öffentliche Adresse MUST NOT eine IP-Adresse sein. Die Passkey-Domain MUST dem Hostnamen der öffentlichen Adresse oder einer übergeordneten Domain davon entsprechen. Die Meldung MUST die betroffene Einstellung nennen und MUST NOT Werte von Geheimnissen enthalten.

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

##### Scenario: Datenbankverbindung ohne Prüfung
- **GIVEN** die Datenbankverbindung verlangt keine Verschlüsselung mit Prüfung von Zertifikat und Namen
- **WHEN** die API außerhalb der Entwicklung startet
- **THEN** startet sie nicht
- **AND** die Meldung nennt die Einstellung ohne Zugangsdaten

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
Keine sichtbaren Änderungen. Aussehen, Sprachen, Themes, Nordlicht und Barrierefreiheit bleiben unverändert.

## 5. API & Backend Requirements
Keine neuen fachlichen Endpoints.

## 7. Design (Technischer Ansatz)
- **Data Protection:** die eingebaute Verschlüsselung per X.509-Zertifikat, Zertifikate aus `/run/secrets`. Beim Planen erprobt: .NET liest und schützt unter Linux auch mit abgelaufenem Zertifikat. Mit einem unpassenden Zertifikat läuft die Anwendung dagegen weiter und schützt mit neuen Schlüsseln; deshalb liest eine eigene Prüfung beim Start jeden vorhandenen Schlüssel. **Frühere Zertifikate müssen dauerhaft aufbewahrt werden,** weil vorhandene Daten mit den alten Schlüsseln geschützt bleiben.
- **Content-Security-Policy:** Der heutige Build enthält ein Inline-Skript, das das Stylesheet erst nachträglich aktiviert (Angular, „critical CSS“). Unter der Richtlinie bliebe die Seite ungestaltet. Dieses Nachladen wird im Build abgeschaltet, nicht die Richtlinie gelockert. Stile, die Angular zur Laufzeit einfügt, bekommen die Nonce, die der Eingang je Antwort in die Seite schreibt. `index.html` darf dafür nicht zwischengespeichert werden. Ob Bootstrap oder eine weitere Bibliothek etwas Zusätzliches braucht, zeigt erst der Browsertest. Braucht eine eine gelockerte Richtlinie, **wird angehalten und gefragt**.
- **Header in nginx:** `add_header` in einem `location` ersetzt die Vorgaben des Servers. Die Angaben werden deshalb zentral gepflegt und an jeder Art von Antwort getestet. Gleichnamige Header der API werden nicht verdoppelt.
- **Datenbankkonten:** Ein Skript legt beim ersten Start der leeren Datenbank beide Konten an. Der Schemaschritt vergibt nach den Migrationen die Rechte der API. Jedes Konto hat eine eigene Geheimnisdatei. Der Notfallweg aus der README nutzt weiterhin das Verwalterkonto.
- **Datenbank-TLS:** PostgreSQL bekommt Zertifikat und Schlüssel und lässt über das Netz nur TLS zu; die Anwendung prüft mit vollständiger Prüfung (`VerifyFull`). Beim Planen erprobt: PostgreSQL lehnt die eingebundene Schlüsseldatei wegen ihrer Rechte ab; eine Kopie mit engen Rechten im flüchtigen Speicher funktioniert.
- **Container:** Einstellungen in der Compose-Datei (nur lesbares Dateisystem, flüchtige Verzeichnisse, entzogene Capabilities, `no-new-privileges`, Grenzen). Die Standardwerte der Grenzen werden unter den Betriebstests gemessen; sie sind kein Lasttest.
- **Tests:** Die Betriebstests werden erweitert. Für die Prüfung der Oberfläche steuert Playwright das installierte Google Chrome gegen die Zusammenstellung. Chrome vertraut dabei **gezielt dem Schlüssel des Testzertifikats**; die Zertifikatsprüfung wird nicht allgemein abgeschaltet. Beim Planen erprobt: So lassen sich Passkeys mit dem virtuellen Authenticator anlegen. Bei der Umsetzung lief die strenge Richtlinie auch auf den Seiten nach der Anmeldung ohne Verstoß; gelockert wurde nichts.
- **Entwicklung:** Aspire bleibt unverändert, vorhandene lokale Daten bleiben erhalten.
- **Verworfen:** `unsafe-inline` für Stile (einfacher, aber schwächer); Schlüsselspeicher eines Anbieters (Hosting offen); Datenbank ohne TLS, weil sie auf demselben Server läuft (die Etappe soll auch nach einer Trennung gelten).

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-27-17-production-hardening.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt: Ohne ihn wird sein Test rot.
- [x] Keine Geheimnisse in Images, Repository oder Logs.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] README, `.env.example`, ADR und Checkliste beschreiben die neuen Dateien, den Zertifikatswechsel und die Ausnahmen. Sie weisen darauf hin, dass der Verlust des Zertifikats für die Schlüssel 2FA unbrauchbar macht.
- [x] Die lokale Entwicklung mit `aspire start` funktioniert unverändert, vorhandene lokale Daten bleiben erhalten.
- [x] Abnahme durch den User, danach Archivierung.
