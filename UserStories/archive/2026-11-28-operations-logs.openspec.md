# Change: Log-Aufbewahrung und Betriebshandbuch (Produktionsreife, Etappe 4b)

> **Status:** archived (abgenommen am 2026-11-28; Requirements in [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-11-28-operations-logs.openspec.md`
> Baut auf [production-runtime](../specs/production-runtime.openspec.md) auf. Offene Punkte: `docs/security/production-checklist.md`.

## 1. Proposal (Why & What)
- **Why:**
  - Die Zusammenstellung legt für ihre Protokolle **weder eine Größen- noch eine Altersgrenze** fest. Was gilt, hängt von der Docker-Einstellung des Servers ab (Docker Desktop nutzt hier von sich aus den Treiber `local`). Ohne Grenze können sie den Datenträger füllen; eine Frist für IP-Adressen gibt es nicht.
  - Beim Neuerstellen eines Containers, also bei Aktualisierungen, **verschwinden** seine Protokolle. Ein Vorfall davor lässt sich nicht mehr nachvollziehen.
  - Die Anleitungen für den Betrieb stehen verstreut in der README. Es fehlt ein Dokument, das bei Alarm und Störung durch die nächsten Schritte führt.
- **What Changes:** Befehle zum Sichern und Prüfen der Protokolle, eine Aktualisierung, die zuerst sichert, eine Größengrenze in Docker, eine Prüfung auf Geheimnisse in allen Protokollen und ein Betriebshandbuch.
- **Impact:** Zusammenstellung in `deploy/`, `deploy/ops.sh`, Betriebstests, Dokumentation. Keine Änderung der Oberfläche und keine neuen HTTP-Endpoints.

**Entschieden vom Product Owner (2026-11-28):**
- Lasttest und Zeitmessungen werden eine **eigene Etappe 4c**, sobald es einen Zielserver gibt.
- Protokolle werden **14 Tage** aufbewahrt.
- Umsetzung mit einem **eigenen Befehl** (nicht journald, kein zentraler Log-Dienst).
- Schutz der Dateien **nur über Dateirechte**.
- Die Datenbank protokolliert Fehler **knapp**, ohne die Zusatzzeilen mit Datenwerten (nach einem beim Planen nachgestellten Fund).
- Browserkennungen und interne Konto-IDs **bleiben** in den Protokollen und werden als personenbezogene Daten benannt.

**Annahmen (mit der Zustimmung zum Plan bestätigt):**
- **Aufruf:** Der Betrieb richtet den Aufruf selbst ein, empfohlen **stündlich**, und ebenso den Prüfbefehl und die Benachrichtigung. **Ohne diese Einrichtung wird nichts gesichert, nichts nach Alter gelöscht und niemand alarmiert.**
- **Alter:** Der letzte erfolgreiche Lauf gilt ab **2 Stunden** als zu alt.
- **Frist:** 14 Tage, einstellbar, mindestens 1 Tag. Maßgeblich ist der Zeitpunkt der Sicherung einer Datei. Eine Zeile kann deshalb um den Abstand zwischen zwei Läufen älter sein als die Frist, bevor sie gelöscht wird.
- **Umfang:** die Dienste Eingang, API, Datenbank und Schemaschritt. Die Ausgaben der Befehle für den Betrieb (Sicherung, Prüfungen) sind nicht enthalten; sie gehen an den Aufrufer.
- **Aktualisieren:** Ein Befehl sichert zuerst die Protokolle und aktualisiert dann. Scheitert die Sicherung, ändert er nichts. Wer den bisherigen Startbefehl direkt verwendet, verliert die noch nicht gesicherten Zeilen.
- **Handbuch:** ein deutsches Dokument; die README enthält danach nur eine Übersicht mit Verweis.

**Grenzen:**
- Nach einem Absturz, einem Neuerstellen ohne den Befehl oder wenn Docker wegen der Größengrenze ältere Zeilen verwirft, **können Zeilen fehlen**. Das wird nicht erkannt.
- An den Grenzen zwischen zwei Läufen können Zeilen doppelt vorkommen.
- Die 14 Tage gelten nur, solange der Befehl erfolgreich läuft.
- Die Dateien sind **nicht gegen Veränderung geschützt**. Wer das ausführende Konto, ein Verwalterkonto oder den Server beherrscht, kann sie lesen, ändern und löschen.
- Kopien außerhalb des Ordners, deren Schutz und deren Frist verantwortet der Betrieb.
- Die Protokolle enthalten personenbezogene Daten: IP-Adressen der Besucher, Browserkennungen (Zugriffsprotokoll des Eingangs) und bei der Verwaltung die interne Konto-ID in der Adresse (Eingang und API). Ob Daten und Frist rechtlich passen, muss der Betrieb selbst beurteilen.
- Manche Fehlermeldungen der Datenbank nennen einen Wert schon in der Meldung selbst, etwa bei einer ungültigen Eingabe. Von Hand ausgeführtes SQL steht bei einem Fehler mit seinen Werten im Protokoll.
- Die Prüfung auf Geheimnisse deckt die getesteten Abläufe ab. Sie belegt nicht, dass nie ein Geheimnis in ein Protokoll gelangen kann.

**Nicht enthalten:** zentraler Log-Dienst und Suche; eigene Benachrichtigungswege; Metriken und Tracing; manipulationssichere Ablage; Lasttest und Zeitmessungen (4c); neue Funktionen der Anwendung für Notfälle.

**Nach dieser Etappe ist die Anwendung noch nicht produktionsreif.**

## 2. User Stories
- Als Betrieb möchte ich Protokolle auch nach einer Aktualisierung einsehen können, um Störungen und Vorfälle nachzuvollziehen.
- Als Betrieb möchte ich, dass alte Protokolle gelöscht werden und der Datenträger nicht voll läuft.
- Als Betrieb möchte ich bei einem Alarm oder einer Störung wissen, was ich als Nächstes tun muss.
- Als Kontoinhaber möchte ich, dass meine Daten nicht unnötig lange und nicht ungeschützt protokolliert werden.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Protokolle sichern
Das System SHALL dem Betrieb einen Befehl bereitstellen, der die Protokollzeilen von Eingang, API, Datenbank und Schemaschritt seit dem letzten erfolgreichen Lauf in einen vom Betrieb gewählten Ordner schreibt, je Zeile mit Zeitpunkt und Dienst erkennbar. Solange die Container und Docker die Zeilen vorhalten, MUST zwischen zwei erfolgreichen Läufen keine Zeile fehlen. Neu angelegte Dateien MUST nur für das ausführende Konto lesbar und schreibbar sein, auch während sie entstehen. Eine unvollständige Sicherung MUST NOT als gesichert gelten; nach einem Fehlschlag MUST der nächste erfolgreiche Lauf die Zeilen nachholen. Der Ordner MUST NOT stillschweigend angelegt werden. Gleichzeitige Läufe MUST NOT zu fehlenden oder vermischten Zeilen führen. Die Ausgabe des Befehls MUST NOT Inhalte der Protokolle enthalten.

##### Scenario: Neue Zeilen werden gesichert
- **GIVEN** die laufende Anwendung im Zielbetrieb und eine frühere Sicherung der Protokolle
- **WHEN** danach Anfragen eingehen und der Betrieb die Protokolle erneut sichert
- **THEN** enthalten die Sicherungen zusammen alle Zeilen der Dienste
- **AND** die Ausgabe des Befehls nennt keine Inhalte

##### Scenario: Gesicherte Protokolle sind nur für das ausführende Konto lesbar
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** haben weder die Gruppe noch andere Konten Rechte an den neuen Dateien

##### Scenario: Sichern der Protokolle scheitert
- **GIVEN** das Sichern ist nicht möglich, etwa weil Docker nicht antwortet oder nicht geschrieben werden kann
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler
- **AND** der Lauf gilt nicht als erfolgreich, und der nächste erfolgreiche Lauf enthält die fehlenden Zeilen

##### Scenario: Ordner für die Protokolle fehlt
- **GIVEN** der gewählte Ordner fehlt oder ist nicht angegeben
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler, der die Einstellung nennt
- **AND** es wird kein Ordner angelegt

##### Scenario: Zwei Läufe zur gleichen Zeit
- **WHEN** das Sichern gestartet wird, während ein Lauf noch läuft
- **THEN** fehlt keine Zeile und keine Datei vermischt zwei Läufe

#### Requirement: Alte Protokolle löschen
Nach einem erfolgreichen Lauf SHALL das System gesicherte Protokolle löschen, die älter als die Aufbewahrungsfrist sind (Standard 14 Tage, mindestens 1 Tag). Die Dateien des aktuellen Laufs MUST erhalten bleiben. Nach einem gescheiterten Lauf MUST nichts gelöscht werden. Dateien, die nicht als gesicherte Protokolle dieser Anwendung erkennbar sind, MUST unberührt bleiben. Eine unzulässige Frist MUST zu einem Fehler führen, ohne etwas zu schreiben oder zu löschen.

##### Scenario: Abgelaufene Protokolle werden gelöscht
- **GIVEN** gesicherte Protokolle innerhalb und außerhalb der Frist
- **WHEN** die Protokolle erfolgreich gesichert wurden
- **THEN** sind nur die abgelaufenen gelöscht

##### Scenario: Nach gescheitertem Sichern bleiben alte Protokolle
- **GIVEN** abgelaufene gesicherte Protokolle
- **WHEN** das Sichern scheitert
- **THEN** bleiben alle vorhandenen Dateien erhalten

##### Scenario: Fremde Dateien im Protokollordner
- **GIVEN** andere alte Dateien im Ordner
- **WHEN** abgelaufene Protokolle gelöscht werden
- **THEN** bleiben die anderen Dateien unverändert

##### Scenario: Unzulässige Frist für Protokolle
- **GIVEN** eine Frist unter einem Tag oder keine ganze Zahl
- **WHEN** der Betrieb die Protokolle sichert
- **THEN** endet der Befehl mit einem Fehler
- **AND** es wird nichts geschrieben oder gelöscht

#### Requirement: Prüfbefehl für die Protokollsicherung
Das System SHALL einen Befehl bereitstellen, der prüft, ob die Protokolle aktuell gesichert sind. Er MUST mit Exitcode 0 enden, wenn der letzte erfolgreiche Lauf höchstens 2 Stunden zurückliegt, mit 1, wenn er länger zurückliegt oder es keinen gibt, und mit 2, wenn er selbst nicht prüfen kann. Maßgeblich MUST der beim Lauf festgehaltene Zeitpunkt sein, nicht die Angabe des Dateisystems. Ein Zeitpunkt in der Zukunft über eine kleine Abweichung der Uhren hinaus MUST als Fehler gelten. Die Ausgabe MUST NOT Inhalte der Protokolle enthalten.

##### Scenario: Protokolle sind aktuell gesichert
- **GIVEN** der letzte erfolgreiche Lauf liegt höchstens 2 Stunden zurück
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 0

##### Scenario: Protokollsicherung ist überfällig
- **GIVEN** der letzte erfolgreiche Lauf liegt länger als 2 Stunden zurück oder es gibt keinen
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Protokollsicherung lässt sich nicht prüfen
- **GIVEN** der Ordner fehlt oder ist nicht lesbar
- **WHEN** der Betrieb die Protokollsicherung prüft
- **THEN** endet der Befehl mit Exitcode 2

#### Requirement: Aktualisieren ohne Verlust der Protokolle
Das System SHALL dem Betrieb einen Befehl zum Starten und Aktualisieren bereitstellen, der zuerst die Protokolle sichert. Scheitert das Sichern, MUST er mit einem Fehler enden und NOT die Container ändern. Bei der ersten Einrichtung ohne vorhandene Container MUST er die Anwendung starten.

##### Scenario: Aktualisieren behält die Protokolle
- **GIVEN** die laufende Anwendung mit noch nicht gesicherten Zeilen
- **WHEN** der Betrieb sie mit dem Befehl aktualisiert und die Container dabei neu erstellt werden
- **THEN** sind die Zeilen von vorher gesichert
- **AND** die Anwendung läuft

##### Scenario: Ohne Protokollsicherung keine Aktualisierung
- **GIVEN** das Sichern der Protokolle scheitert
- **WHEN** der Betrieb aktualisieren will
- **THEN** endet der Befehl mit einem Fehler
- **AND** die laufenden Container bleiben unverändert

##### Scenario: Erste Einrichtung
- **GIVEN** es gibt noch keine Container
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** läuft danach die Anwendung

#### Requirement: Begrenzte Protokolle in Docker
Die Container der Zusammenstellung SHALL ihre Protokolle in Docker nur bis zu einer festen Größe je Container vorhalten. Die Grenze MUST für jeden Dienst gelten und vom Betrieb angepasst werden können.

##### Scenario: Protokolle füllen den Datenträger nicht
- **WHEN** die Anwendung im Zielbetrieb läuft
- **THEN** gilt für die Protokolle jedes Containers eine Größengrenze

#### Requirement: Keine Geheimnisse in den Protokollen
Bei Registrierung, Bestätigung, Anmeldung mit Passwort, zweitem Faktor und Passkey, Wiederherstellungscode, Zurücksetzen und Ändern des Passworts, Verwaltung sowie beim Starten, Sichern und bei Störungen von Datenbank und Mailserver MUST NOT ein Protokoll eines Dienstes oder eine Ausgabe der Befehle für den Betrieb Passwörter, Codes, Tokens, 2FA-Schlüssel, Sitzungs-Cookies oder Zugangsdaten enthalten. Das gilt auch für gescheiterte Anfragen.

##### Scenario: Abläufe hinterlassen keine Geheimnisse
- **GIVEN** die Anwendung im Zielbetrieb
- **WHEN** die genannten Abläufe erfolgreich und fehlerhaft durchlaufen werden
- **THEN** enthält keines der Protokolle und keine Ausgabe eines der dabei verwendeten Geheimnisse

#### Requirement: Knappe Fehlermeldungen der Datenbank
Die Datenbank des Zielbetriebs SHALL Fehler ohne die Zusatzzeilen protokollieren, die Datenwerte nennen können (Einzelheiten, Hinweise und Zusammenhang). Fehlermeldung und ausgeführte Anweisung bleiben. Die Einstellung MUST NOT vom Betrieb abschaltbar sein.

##### Scenario: Gleichzeitige Registrierung nennt die Adresse in keinem Protokoll
- **GIVEN** mehrere gleichzeitige Registrierungen derselben Adresse, von denen eine an der Datenbank scheitert
- **WHEN** man die Protokolle aller Dienste liest
- **THEN** ist der Fehler der Datenbank zu erkennen
- **AND** kein Protokoll nennt die Adresse

#### Requirement: Betriebshandbuch
Das Projekt SHALL ein Betriebshandbuch enthalten. Es MUST Einrichtung, Aktualisierung, regelmäßige Aufgaben, jeden Befehl für den Betrieb mit der Bedeutung seiner Exitcodes, das Vorgehen bei jedem Alarm, bei typischen Störungen und bei einem Sicherheitsvorfall sowie die Wiederherstellung beschreiben. Befehle, die nicht in einer Testumgebung ausgeführt wurden, MUST als ungeprüft gekennzeichnet sein. Fehlt für ein beschriebenes Vorgehen eine Funktion, MUST das Handbuch die Lücke nennen. Das Handbuch MUST NOT Geheimnisse enthalten.

##### Scenario: Jeder Befehl des Betriebs steht im Handbuch
- **WHEN** man die Befehle für den Betrieb mit dem Handbuch vergleicht
- **THEN** ist jeder darin beschrieben

##### Scenario: Verweise im Handbuch stimmen
- **WHEN** man die Verweise im Handbuch auf Dateien und Abschnitte prüft
- **THEN** führt jeder zu einem vorhandenen Ziel

### MODIFIED Requirements
Keine.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
Keine sichtbaren Änderungen.

## 5. API & Backend Requirements
Keine neuen HTTP-Endpoints. Alles läuft als Befehl auf dem Server. Kein Container MUST Zugriff auf die Steuerung von Docker oder auf den Ordner der Protokolle erhalten.

## 7. Design (Technischer Ansatz)
Beim Planen erprobt (2026-11-28); Einzelheiten stehen im Plan. Zu klären waren:
- Wie sich die neuen Zeilen seit dem letzten Lauf lückenlos aus Docker lesen lassen, auch bei Zeilen mit gleichem Zeitpunkt, bei neu erstellten Containern und bei mehr Zeilen, als eine Datei im Speicher fassen soll.
- Welcher Treiber und welche Werte die Größengrenze setzen, und ob das Lesen der Protokolle damit weiter funktioniert.
- Wie der Befehl auf Linux und macOS ohne zusätzliche Werkzeuge Dateirechte, gleichzeitige Läufe und Zeitrechnung umsetzt. **Ergebnis:** keine Sperre; jeder Lauf schreibt eine eigene Datei und setzt den Stand nur nach Erfolg auf seine Startzeit. Gleichzeitige Läufe erzeugen höchstens doppelte Zeilen, und nach einem Absturz bleibt nichts blockiert.
- **Geklärt:** In den Protokollen aus allen 102 Betriebstests standen keine E-Mail-Adressen, Tokens, Passwort-Hashes, Testpasswörter oder Cookie-Werte. Nachgestellt wurde dagegen: Bei gleichzeitiger Registrierung derselben Adresse nannte das Datenbankprotokoll die Adresse (Zeile `DETAIL`). Mit `log_error_verbosity=terse` entfällt diese Zeile.

**Weitere Haltepunkte:** Lässt sich eine Requirement nur mit einem neuen Paket oder Image, Root, einer zusätzlichen Capability, Zugriff eines Containers auf Docker oder dem Abschalten von Fehlermeldungen erfüllen, wird vorher gefragt.

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-28-20-operations-logs.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt: Ohne ihn wird sein Test rot. Gegenproben laufen nur in einer Kopie des Repositorys.
- [x] Keine Geheimnisse oder gesicherten Protokolle im Repository, in Images oder in Ausgaben.
- [x] Vorhandene lokale Daten bleiben unberührt; `aspire start` funktioniert weiter.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] Handbuch, README, `.env.example`, ADR und Checkliste sind aktuell; die Checkliste nennt Etappe 4c (Lasttest und Zeitmessungen auf dem Zielserver) als offen.
- [x] Abnahme durch den User, danach Archivierung.
