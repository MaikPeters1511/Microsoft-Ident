# Change: Zuverlässige Zustellung (Produktionsreife, Etappe 3)

> **Status:** in-progress (umgesetzt am 2026-11-27, Abnahme offen)
> Ablage: `UserStories/delivery-reliability.openspec.md` (nach Abschluss: `UserStories/archive/YYYY-MM-DD-delivery-reliability.openspec.md`)
> Baut auf `account-authentication.openspec.md` und [production-runtime](specs/production-runtime.openspec.md) auf. Offene Punkte: `docs/security/production-checklist.md`.

## 1. Proposal (Why & What)
- **Why:**
  - Offene Nachrichten liegen nur im Arbeitsspeicher. Ein Neustart verwirft sie. Sicherheitshinweise wie „Passwort geändert“ oder „Neuer Passkey“ lassen sich nicht erneut anfordern.
  - Nach drei Wiederholungen innerhalb von rund 20 Sekunden wird eine Nachricht aufgegeben. Eine kurze Wartung des Mailservers genügt dafür.
  - Endgültig gescheiterte Nachrichten und Registrierungen stehen nur im Log. Niemand erfährt davon.
- **What Changes:** Nachrichten dauerhaft speichern und 24 Stunden lang wiederholen. Links mit Tokens erst beim Versand erzeugen. Ein Prüfbefehl für den Betrieb meldet Gescheitertes und Festhängendes; zwei weitere Befehle stellen erneut zu oder verwerfen.
- **Impact:** Application (Inhalt der Nachrichten, Zeitpunkt der Links), Api (Warteschlangen, Befehle), Infrastructure (Speicher in PostgreSQL, Fehlerarten des Mailversands), Schemaschritt und Datenbankrechte, Betriebstests, README. Neue Abhängigkeit: `WolverineFx.PostgreSQL`. Keine Änderung der Oberfläche.

**Entschieden vom Product Owner (2026-11-27):**
- Dauerhafte Zustellung mit der **Persistenz von Wolverine**. Die frühere Entscheidung gegen eine Outbox ist damit aufgehoben.
- Alarme über einen **Prüfbefehl**, den der Betrieb selbst regelmäßig aufruft.

**Annahmen (mit der Zustimmung zum Plan bestätigt):**
- **Fristen:** 24 Stunden lang wird zugestellt. Zugestelltes ist spätestens nach 1 Stunde gelöscht. Gescheitertes bleibt 7 Tage sichtbar. Nach 15 Minuten ohne Zustellung gilt eine Nachricht als festhängend.
- **Gespeichert werden** Empfängeradresse, Kontokennung, Art, Sprache, Zeitpunkte, bei Nachrichten zur Administratorrolle die Angaben zu den Anmeldeverfahren sowie technische Angaben zur Zustellung. Die Adressen sind personenbezogene Daten.
- **Kleine Lücke:** Eine Nachricht wird unmittelbar **nach** der zugehörigen Änderung gespeichert, nicht in derselben Transaktion. Bricht die API genau dazwischen ab oder scheitert das Speichern, fehlt die Nachricht. (Bei der Umsetzung bestätigt: Wolverine wirft dann nicht, die Änderung bleibt erfolgreich, und nur das Log nennt die verlorene Nachricht.)
- **Doppelte Zustellung** ist möglich, wenn die API nach der Annahme durch den Mailserver abbricht, bevor sie das vermerkt hat.
- **Nur im Arbeitsspeicher bleiben** Registrierungen (sie enthalten das Passwort) sowie noch nicht verarbeitete Anforderungen wie „Passwort vergessen“. Nach einem Neustart muss die Person sie wiederholen.
- Der Betrieb richtet den regelmäßigen Aufruf des Prüfbefehls und die Benachrichtigung selbst ein. **Ohne diese Einrichtung alarmiert niemand.** Fällt die API ganz aus, scheitert auch der Aufruf; das soll als Alarm zählen.

**Nicht enthalten:** Sicherung und Wiederherstellung, Aufbewahrung der Logs, Betriebshandbuch, Lasttest (Etappe 4); eine Ansicht in der Verwaltung; Webhooks oder eigene Benachrichtigungswege; Mehrinstanzbetrieb; Änderungen an der Mailgrenze (zählt weiter je API-Instanz); Verschlüsselung der Datenbankinhalte.

**Nach dieser Etappe ist die Anwendung noch nicht produktionsreif.**

## 2. User Stories
- Als Kontoinhaber möchte ich Sicherheitshinweise auch dann erhalten, wenn die Anwendung neu startet oder der Mailserver eine Weile ausfällt.
- Als Betrieb möchte ich erfahren, wenn Nachrichten oder Registrierungen scheitern, und sie nach behobener Störung erneut zustellen.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Dauerhafte Zustellung
Das System SHALL jede zum Versand angenommene Nachricht dauerhaft speichern, sodass sie Neustarts der API und neu erstellte Container übersteht. Es MUST die Zustellung mit wachsenden Abständen bis zu 24 Stunden nach der Annahme wiederholen. Als sofort endgültig MUST NOT mehr gelten als die Ablehnung der Nachricht oder ihres Empfängers durch den Mailserver; Fehler bei Verbindung, Verschlüsselung, Zertifikat oder Anmeldung MUST wiederholt werden. Die Regeln zur Verschlüsselung und Zertifikatsprüfung gelten für jeden Versuch. Eine zugestellte Nachricht MUST NOT erneut zugestellt und MUST spätestens 1 Stunde nach der Zustellung nicht mehr gespeichert sein.

##### Scenario: Neustart bei offener Nachricht
- **GIVEN** eine noch nicht zugestellte Nachricht, weil der Mailserver nicht erreichbar ist
- **WHEN** die API neu erstellt wird und der Mailserver danach wieder erreichbar ist
- **THEN** wird die Nachricht zugestellt

##### Scenario: Mailserver nimmt vorübergehend nicht an
- **GIVEN** der Mailserver ist nicht erreichbar oder weist die Anmeldung ab
- **WHEN** die Störung innerhalb von 24 Stunden behoben wird
- **THEN** wird die Nachricht ohne Zutun zugestellt

##### Scenario: Mailserver lehnt die Nachricht endgültig ab
- **WHEN** der Mailserver den Empfänger endgültig ablehnt
- **THEN** wird die Zustellung nicht wiederholt
- **AND** die Nachricht gilt als gescheitert

##### Scenario: Zustellung wird nach der Frist aufgegeben
- **GIVEN** eine Nachricht, die seit mehr als 24 Stunden nicht zugestellt werden konnte
- **WHEN** der nächste Versuch scheitert
- **THEN** gilt sie als gescheitert

##### Scenario: Zugestellte Nachricht bleibt nicht gespeichert
- **WHEN** eine Nachricht zugestellt wurde
- **THEN** ist sie spätestens nach 1 Stunde nicht mehr gespeichert

#### Requirement: Keine Geheimnisse in gespeicherten Nachrichten
Gespeicherte Daten zur Zustellung, auch zu gescheiterten Nachrichten und in deren Fehlerangaben, MUST NOT Passwörter, Codes, Tokens oder Links mit Tokens enthalten. Ein Link zum Bestätigen oder Zurücksetzen MUST erst beim Versand erzeugt werden; seine Gültigkeit beginnt dann. Beim Versand MUST dieselbe Voraussetzung gelten wie beim Anfordern. Ist sie entfallen, MUST nichts versendet werden, ohne dass die Nachricht als gescheitert gilt. Eine Registrierung und ihr Passwort MUST NOT dauerhaft gespeichert werden.

##### Scenario: Gespeicherte Nachricht enthält kein Token
- **GIVEN** nicht zustellbare Nachrichten zum Bestätigen und zum Zurücksetzen
- **WHEN** man die gespeicherten Daten liest
- **THEN** enthalten sie weder Link noch Token noch Passwort

##### Scenario: Verzögerter Link funktioniert
- **GIVEN** eine Nachricht zum Zurücksetzen konnte erst später zugestellt werden
- **WHEN** der Inhaber den Link darin verwendet
- **THEN** kann er sein Passwort neu setzen

##### Scenario: Anlass ist inzwischen entfallen
- **GIVEN** eine offene Bestätigungsnachricht
- **WHEN** das Konto vor ihrer Zustellung bestätigt wird
- **THEN** wird sie nicht versendet
- **AND** sie gilt nicht als gescheitert

##### Scenario: Registrierung wird nicht gespeichert
- **GIVEN** eine Registrierung, die nicht verarbeitet werden kann
- **WHEN** man die gespeicherten Daten liest
- **THEN** enthalten sie das Passwort nicht

#### Requirement: Dauerhafte Zustellung verrät keine Konten
Das Speichern von Nachrichten MUST NOT dazu führen, dass sich anhand der Antwort oder ihrer Dauer unterscheiden lässt, ob zu einer Adresse ein Konto existiert. Das gilt besonders für Anmeldeversuche, die bei einem vorhandenen Konto die automatische Sperre auslösen.

##### Scenario: Sperrende Anmeldung verrät das Konto nicht
- **GIVEN** je eine Adresse mit und ohne Konto, jeweils einen Fehlversuch vor der Grenze
- **WHEN** der nächste Anmeldeversuch scheitert und das Speichern der Nachricht langsam ist
- **THEN** unterscheiden sich Antwort und Dauer nicht erkennbar

#### Requirement: Prüfbefehl für den Betrieb
Das System SHALL im Container der API einen Befehl bereitstellen, den der Betrieb ohne Zugang von außen aufruft. Er MUST mit Exitcode 0 enden, wenn nichts vorliegt, mit 1, wenn Nachrichten gescheitert sind, eine Nachricht seit mehr als 15 Minuten offen ist oder eine Registrierung gescheitert ist, und mit 2, wenn er selbst nicht prüfen kann. Die Ausgabe MUST Anzahl, Art und Alter nennen und MUST NOT Adressen, Kontokennungen, Inhalte oder Geheimnisse enthalten. Von einer gescheiterten Registrierung MUST nur Zeitpunkt und Art des Fehlers festgehalten werden. Kann nicht einmal das gespeichert werden, steht der Fehler im Log.

##### Scenario: Nichts zu melden
- **WHEN** keine Nachricht und keine Registrierung gescheitert ist und keine festhängt
- **THEN** endet der Prüfbefehl mit Exitcode 0

##### Scenario: Gescheiterte Zustellung wird gemeldet
- **GIVEN** eine gescheiterte Nachricht
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1 und nennt Anzahl und Art
- **AND** die Ausgabe enthält keine Adresse

##### Scenario: Festhängende Nachricht wird gemeldet
- **GIVEN** eine Nachricht ist seit mehr als 15 Minuten offen
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1

##### Scenario: Gescheiterte Registrierung wird gemeldet
- **GIVEN** eine angenommene Registrierung konnte nicht verarbeitet werden
- **WHEN** wieder gespeichert werden kann und der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1
- **AND** die Ausgabe enthält weder Adresse noch Passwort

##### Scenario: Prüfung ist nicht möglich
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe

#### Requirement: Gescheitertes behandeln
Das System SHALL dem Betrieb Befehle im Container bereitstellen, um alle gescheiterten Nachrichten erneut zur Zustellung einzustellen oder Gescheitertes zu verwerfen. Erneut eingestellte Nachrichten bekommen wieder 24 Stunden. Gescheiterte Registrierungen lassen sich nur verwerfen. Ohne Zutun MUST Gescheitertes spätestens nach 7 Tagen gelöscht werden.

##### Scenario: Nach behobener Störung erneut zustellen
- **GIVEN** eine gescheiterte Nachricht und die Ursache ist behoben
- **WHEN** der Betrieb sie erneut einstellt
- **THEN** wird sie zugestellt
- **AND** der Prüfbefehl meldet nichts mehr

##### Scenario: Gescheitertes verwerfen
- **WHEN** der Betrieb Gescheitertes verwirft
- **THEN** ist es nicht mehr gespeichert
- **AND** der Prüfbefehl meldet nichts mehr

##### Scenario: Gescheitertes läuft ab
- **GIVEN** Gescheitertes ist älter als 7 Tage
- **WHEN** die Anwendung läuft
- **THEN** wird es gelöscht

#### Requirement: Speicher der Zustellung mit eingeschränkten Rechten
Im Zielbetrieb MUST der Schemaschritt alles anlegen und ändern, was die Zustellung in der Datenbank braucht. Die API MUST damit allein mit ihrem eingeschränkten Konto arbeiten und MUST NOT dafür das Schema ändern dürfen. Ihre Rechte am Admin-Protokoll bleiben unverändert.

##### Scenario: Zustellung mit eingeschränkten Rechten
- **GIVEN** der Zielbetrieb mit den getrennten Datenbankkonten
- **WHEN** Nachrichten gespeichert, wiederholt, zugestellt und gelöscht werden
- **THEN** gelingt das mit dem Konto der API
- **AND** dieses Konto kann die Tabellen der Zustellung weder ändern noch löschen

### MODIFIED Requirements
Keine.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
Keine sichtbaren Änderungen. Texte, Sprachen und Betreffzeilen der Nachrichten bleiben unverändert.

## 5. API & Backend Requirements
Keine neuen HTTP-Endpoints. Die Befehle laufen im Container wie `migrate` und `healthcheck`.

## 7. Design (Technischer Ansatz)
Beim Planen erprobt (2026-11-27); Einzelheiten stehen im Plan.

- **Persistenz:** `WolverineFx.PostgreSQL` 6.65.1 (MIT). **Nur** die Warteschlange der Nachrichten ist dauerhaft. Ein Test MUST alle Nachrichtenarten erfassen.
- **Wichtiger Befund:** Sobald ein Datenbankspeicher eingerichtet ist, schreibt Wolverine auch **nicht dauerhafte** Nachrichten dorthin, wenn sie endgültig scheitern. Eine Registrierung lag so mit **Passwort im Klartext** in der Tabelle. Deshalb zwei unabhängige Schutzschichten: Jede andere Nachricht als die Mail wird nach einem Fehler **verworfen**, und das Passwort ist von der gespeicherten Form **ausgeschlossen**. Direkt aufgerufene Befehle (etwa die Anmeldung) melden ihren Fehler weiterhin und wurden nicht gespeichert.
- **Inhalt:** Die gespeicherte Nachricht nennt die Absicht (Art, Konto, Empfänger, Sprache) und den Annahmezeitpunkt. Token und Link entstehen beim Versand. Auf die Verschlüsselung von Wolverine verlässt sich der Entwurf nicht. Fehlertexte werden gespeichert; die Anwendung gibt ihnen deshalb eigene, unbedenkliche Texte.
- **Frist:** Wiederholungen ohne feste Anzahl, die Anwendung gibt nach 24 Stunden seit der Annahme auf. Erneutes Zustellen setzt den Annahmezeitpunkt neu; ohne das behielte die Nachricht ihren alten Zeitpunkt.
- **Datenbank:** Die Tabellen liegen im vorhandenen Schema `public` mit dem Präfix `wolverine_`, nicht in einem eigenen Schema. Ein eigenes Schema hätte `app_owner` ein zusätzliches Recht oder einen Eingriff in die Ersteinrichtung abverlangt. So reichen die Rechte aus Etappe 2, und fremde Tabellen blieben im Versuch unverändert. Der Schemaschritt legt sie an; die API legt im Betrieb nichts an.
- **Betriebsart:** eine Instanz. Offene Nachrichten werden nach einem Abbruch sofort wieder übernommen.
- **Start ohne Datenbank:** Die API startet dann nicht mehr; im Betrieb startet der Container neu. Tests ohne Datenbank schalten die Persistenz mit einer Funktion von Wolverine ab, ohne Konfigurationsschalter.
- **Zeitverhalten:** Die Nachricht zur automatischen Sperre wird in der Anfrage nur im Arbeitsspeicher vorgemerkt und danach gespeichert. Die Anfrage selbst arbeitet damit wie bisher. Neben dem automatisierten Test wurde mit vorab festgelegtem Kriterium gemessen: erfüllt (Verhältnis 1,009, 58 %). Die Variante ohne Aufschieben erfüllte es ebenfalls (1,010, 55 %); die lokale Messung unterscheidet die beiden also nicht.
- **Befehle:** `delivery-check`, `delivery-retry`, `delivery-discard` im Image der API. Eine Abfrage liefert standardmäßig höchstens 100 Einträge; die Befehle berücksichtigen das.
- **Gemessen:** Zugestelltes wird mit Standardwerten nach etwa 5 bis 6 Minuten gelöscht. Wartende Wiederholungen überstanden einen harten Abbruch samt Zähler und Zeitpunkt; ein Abbruch mitten im Versand führt zu einem erneuten Versuch.
- **Verworfen (Entscheidung des Product Owners oder Sicherheit):** eigene Outbox-Tabelle; weiter ohne Speicherung; Webhook und Verwaltungsansicht; Nachrichten mit fertigem Link speichern; Registrierung mit Passwort oder Passwort-Hash speichern.

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-27-18-delivery-reliability.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt: Ohne ihn wird sein Test rot.
- [x] Keine Passwörter, Codes, Tokens oder Links in gespeicherten Daten, Logs, Ausgaben oder im Repository.
- [x] Das Zeitverhalten ist mit vorab festgelegtem Kriterium gemessen und die Ergebnisse sind festgehalten.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] README, ADR und Checkliste beschreiben Befehle, regelmäßigen Aufruf, Fristen und Grenzen.
- [x] Die lokale Entwicklung mit `aspire start` funktioniert, vorhandene lokale Daten bleiben erhalten.
- [ ] Abnahme durch den User, danach Archivierung.
