# Change: Sicherung und Wiederherstellung (Produktionsreife, Etappe 4a)

> **Status:** archived (abgenommen am 2026-11-28; Requirements in [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-11-28-backup-restore.openspec.md`
> Baut auf [production-runtime](../specs/production-runtime.openspec.md) auf. Offene Punkte: `docs/security/production-checklist.md`.

## 1. Proposal (Why & What)
- **Why:**
  - Es gibt **keine Datensicherung**. Geht der Server oder ein Volume verloren, sind alle Konten verloren.
  - Datenbank, Schlüssel der Anwendung und die Zertifikate für diese Schlüssel gehören zusammen. Fehlt ein Teil, ist mindestens die 2FA aller Konten unbrauchbar.
  - Eine Sicherung, deren Wiederherstellung nie erprobt wurde, ist keine verlässliche Sicherung.
- **What Changes:** Befehle für den Betrieb, die eine verschlüsselte und signierte Sicherung erstellen, ihr Alter und ihre Unversehrtheit prüfen und sie in eine leere Umgebung wiederherstellen. Nach der Wiederherstellung gelten keine alten Sitzungen, Links und gespeicherten Nachrichten mehr. Die Wiederherstellung wird automatisiert getestet.
- **Impact:** Zusammenstellung in `deploy/`, Befehle für den Betrieb, Infrastructure (Zurücksetzen nach der Wiederherstellung), Betriebstests, README. Keine Änderung der Oberfläche.

**Entschieden vom Product Owner (2026-11-28):**
- Etappe 4 wird geteilt: **zuerst Sicherung** (4a), danach Logs, Betriebshandbuch und Lasttest (4b).
- Höchstens **24 Stunden** Datenverlust.
- Sicherung in einen **wählbaren Ordner**; das Kopieren auf ein anderes Gerät übernimmt der Betrieb.
- Sicherungen werden **verschlüsselt**.
- Sicherungen werden **signiert**, damit die Wiederherstellung ihre Herkunft prüft.
- Verschlüsselt und signiert wird mit **GnuPG** (nach Messung beim Planen; ersetzt die zuerst angenommenen Zertifikate).
- Gelesen wird die Datenbank mit einem **neuen Konto, das nur lesen darf**.

**Annahmen (mit der Zustimmung zum Plan bestätigt):**
- **Inhalt:** Datenbank der Anwendung und Schlüssel der Anwendung. **Nicht enthalten** sind Zertifikate, private Schlüssel, Geheimnisdateien und Einstellungen; der Betrieb sichert sie getrennt.
- **Schlüssel:** Zwei neue GnuPG-Schlüsselpaare ohne Ablaufdatum, getrennt von den vorhandenen Zertifikaten. Zum Verschlüsseln hat der Server nur den **öffentlichen** Schlüssel. Den privaten Schlüssel dazu bewahrt der Betrieb getrennt vom Server auf; er darf mit einem Passwort geschützt sein, das beim Wiederherstellen als Datei angegeben wird. Zum Signieren hat der Server einen eigenen privaten Schlüssel ohne Passwort; dessen öffentlichen Teil bewahrt der Betrieb auch außerhalb des Servers auf.
- **Vorhandene Datenbank:** Das Nur-Lese-Konto entsteht beim ersten Start einer leeren Datenbank. Für eine früher angelegte Datenbank muss der Betrieb es einmalig per beschriebenem SQL anlegen; ohne das scheitert der Schemaschritt.
- **Aufruf:** Die Sicherung läuft, ohne die Anwendung anzuhalten. Der Betrieb ruft sie mindestens täglich auf und richtet auch den Prüfbefehl und die Benachrichtigung ein. **Ohne diese Einrichtung entsteht keine Sicherung und niemand wird alarmiert.**
- **Aufbewahrung:** 14 Tage, einstellbar, mindestens 1 Tag.
- **Prüfung:** Eine Sicherung gilt ab 26 Stunden als zu alt.
- **Nach der Wiederherstellung** werden alle Sitzungen und früher versendeten Links ungültig. Gespeicherte offene und gescheiterte Nachrichten sowie Vermerke über gescheiterte Registrierungen werden verworfen. Eine noch nie zugestellte Nachricht kann dadurch verloren gehen.

**Folgen einer Wiederherstellung, die sich damit nicht verhindern lassen** (der Datenstand ist bis zu 24 Stunden alt oder älter, wenn eine ältere Sicherung gewählt wird):
- Frühere Passwörter und seitdem entfernte Passkeys gelten wieder.
- Änderungen an der 2FA sind rückgängig: Ein früherer Authenticator-Schlüssel gilt wieder, seitdem verbrauchte Wiederherstellungscodes sind wieder gültig, eine seitdem eingerichtete 2FA fehlt.
- Seitdem gesperrte Konten sind frei, entzogene Administratorrollen zurück.
- Seitdem angelegte Konten fehlen. Gelöschte Konten sind wieder da. In Sicherungen bleiben ihre Daten bis zum Ende der Aufbewahrungsfrist.
- Einträge im Admin-Protokoll seit der Sicherung fehlen.
- Vermerke über bereits benutzte Einmalcodes und Passkey-Anfragen seit der Sicherung fehlen.

**Grenzen:**
- Die Signatur schützt vor allen, die nur an die Sicherungen kommen. Wer den Server beherrscht, kann gültig signierte Sicherungen erzeugen.
- Wer in den Zielordner schreiben kann, kann Sicherungen **löschen** oder durch ältere, echte ersetzen. Gegen Löschen helfen nur Kopien außerhalb seiner Reichweite. Vor der Wiederherstellung muss der Betrieb den Zeitpunkt der Sicherung prüfen.
- Eine Sicherung auf demselben Server hilft bei dessen Ausfall nicht.
- Der Prüfbefehl belegt nicht, dass sich eine Sicherung entschlüsseln lässt; dafür fehlt dem Server der private Schlüssel. Das zeigt nur eine Probe-Wiederherstellung durch den Betrieb.
- Die Dauer einer Wiederherstellung ist nicht zugesichert.

**Nicht enthalten:** Übertragung auf ein entferntes Ziel; Wiederherstellung auf einen beliebigen Zeitpunkt; Wiederherstellung einzelner Konten; Einrichtung des Zeitplans auf dem Server; Sicherung der Zertifikate und Geheimnisse; Aufbewahrung der Logs, vollständiges Betriebshandbuch und Lasttest (4b).

**Nach dieser Etappe ist die Anwendung noch nicht produktionsreif.**

## 2. User Stories
- Als Betrieb möchte ich täglich eine geschützte Sicherung erstellen, damit ein Ausfall höchstens 24 Stunden an Daten kostet.
- Als Betrieb möchte ich eine Sicherung auf einem neuen Server wiederherstellen, damit sich die Personen wieder anmelden können.
- Als Betrieb möchte ich erfahren, wenn keine aktuelle, unversehrte Sicherung vorliegt.
- Als Kontoinhaber möchte ich, dass meine Daten in Sicherungen geschützt sind und eine Wiederherstellung keine alten Anmeldungen wiederbelebt.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Geschützte Sicherung
Das System SHALL dem Betrieb einen Befehl bereitstellen, der im laufenden Betrieb die Datenbank und die Schlüssel der Anwendung als **eine** zusammengehörige Sicherung in einen vom Betrieb gewählten Ordner schreibt. Die Anwendung MUST dabei nutzbar bleiben, und alle Schlüssel, die für die gesicherten Daten nötig sind, MUST enthalten sein. Die Datenbank MUST dabei mit einem eigenen Konto gelesen werden, das weder Daten noch Schema ändern kann; die API MUST NOT dessen Zugangsdaten erhalten. Die Sicherung MUST verschlüsselt und signiert sein und ihren Zeitpunkt geschützt gegen Veränderung enthalten. Der Server MUST NOT den privaten Schlüssel zum Entschlüsseln benötigen. Unverschlüsselte Inhalte MUST NOT in den Zielordner oder in dauerhaften Speicher gelangen. Eine unvollständige Sicherung MUST NOT als Sicherung gelten. Scheitert der Lauf, MUST der Befehl mit einem Fehler enden und vorhandene Sicherungen unverändert lassen. Ausgaben MUST NOT Geheimnisse oder Inhalte der Daten enthalten.

##### Scenario: Sicherung im laufenden Betrieb
- **GIVEN** die laufende Anwendung im Zielbetrieb
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** liegt eine neue vollständige Sicherung im gewählten Ordner
- **AND** die Anwendung bleibt währenddessen nutzbar

##### Scenario: Das Konto der Sicherung kann nur lesen
- **WHEN** mit den Zugangsdaten der Sicherung Daten angelegt, geändert oder gelöscht oder das Schema geändert werden soll
- **THEN** lehnt die Datenbank das ab

##### Scenario: Sicherung verrät ihren Inhalt nicht
- **GIVEN** eine Sicherung mit Konten
- **WHEN** jemand ohne den privaten Schlüssel die Dateien im Zielordner liest
- **THEN** findet er weder Adressen noch Passwort-Hashes noch Schlüssel der Anwendung

##### Scenario: Sicherung scheitert
- **GIVEN** eine frühere Sicherung im Zielordner und die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** endet der Befehl mit einem Fehler ohne Geheimnisse in der Ausgabe
- **AND** es gibt keine neue Sicherung und die frühere bleibt unverändert

##### Scenario: Schlüsselangaben für die Sicherung fehlen
- **GIVEN** der öffentliche Schlüssel zum Verschlüsseln oder der private Schlüssel zum Signieren fehlt oder ist unbrauchbar
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** wird nichts in den Zielordner geschrieben
- **AND** die Meldung nennt die betroffene Angabe

#### Requirement: Herkunft und Unversehrtheit
Die Wiederherstellung SHALL vor jeder Änderung am Ziel prüfen, dass die Sicherung mit einem Schlüssel signiert ist, dessen öffentlichen Teil der Betrieb dafür angibt, dass sie vollständig und unverändert ist und dass sie sich entschlüsseln lässt. Ein mit der Sicherung mitgelieferter Schlüssel MUST NOT als Vertrauensgrundlage dienen. Besteht eine Prüfung nicht, MUST das Ziel unverändert bleiben. Die Prüfung MUST NOT abschaltbar sein. Der Betrieb MUST vor dem Wiederherstellen den Zeitpunkt der Sicherung sehen.

##### Scenario: Fremde Sicherung wird abgelehnt
- **GIVEN** eine gültig verschlüsselte Sicherung, die mit einem anderen Schlüssel oder gar nicht signiert ist
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** wird sie abgelehnt
- **AND** das Ziel bleibt unverändert

##### Scenario: Veränderte Sicherung wird abgelehnt
- **GIVEN** eine Sicherung, die verändert oder abgeschnitten wurde
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** wird sie abgelehnt
- **AND** das Ziel bleibt unverändert

##### Scenario: Falscher privater Schlüssel
- **GIVEN** ein privater Schlüssel, der nicht zur Sicherung passt
- **WHEN** der Betrieb sie wiederherstellen will
- **THEN** endet die Wiederherstellung mit einem Fehler ohne Geheimnisse in der Ausgabe
- **AND** das Ziel bleibt unverändert

#### Requirement: Wiederherstellung in eine leere Umgebung
Das System SHALL eine Sicherung in eine leere Zielumgebung wiederherstellen, mit den Zertifikaten und Geheimnissen, die der Betrieb getrennt gesichert hat. Danach MUST der Stand von Konten, Rollen, Sperren, 2FA, Passkeys und Admin-Protokoll dem gesicherten entsprechen, abgesehen von den Änderungen aus der Requirement „Keine alten Anmeldungen nach der Wiederherstellung“; Passkeys bleiben bei unverändertem Namen der Anwendung nutzbar. Die Rechte der Datenbankkonten MUST wie nach dem Schemaschritt gelten. Ein Ziel, das schon Daten oder Schlüssel der Anwendung enthält, MUST abgelehnt und nicht verändert werden. Bricht die Wiederherstellung ab, MUST die Anwendung NOT mit dem unvollständigen Stand starten.

##### Scenario: Anmeldung nach der Wiederherstellung
- **GIVEN** eine Sicherung mit einem Konto mit aktiver 2FA und eine leere Umgebung
- **WHEN** der Betrieb die Sicherung wiederherstellt und die Anwendung startet
- **THEN** kann sich der Inhaber mit demselben Passwort und demselben zweiten Faktor anmelden

##### Scenario: Passkey nach der Wiederherstellung
- **GIVEN** eine Sicherung mit einem Konto mit Passkey
- **WHEN** sie unter demselben Namen der Anwendung wiederhergestellt wurde
- **THEN** kann sich der Inhaber mit diesem Passkey anmelden

##### Scenario: Eingeschränkte Rechte nach der Wiederherstellung
- **WHEN** eine Sicherung wiederhergestellt wurde
- **THEN** kann die Anwendung arbeiten
- **AND** ihr Datenbankkonto kann weder das Schema noch vorhandene Einträge im Admin-Protokoll ändern

##### Scenario: Ziel enthält schon Daten
- **GIVEN** ein Ziel mit Daten oder Schlüsseln der Anwendung
- **WHEN** der Betrieb eine Sicherung wiederherstellen will
- **THEN** wird die Wiederherstellung abgelehnt
- **AND** die vorhandenen Daten bleiben unverändert

##### Scenario: Wiederherstellung bricht ab
- **GIVEN** eine Wiederherstellung, die nach Beginn der Änderungen scheitert
- **WHEN** der Betrieb die Anwendung starten will
- **THEN** nimmt sie keine Anfragen an

#### Requirement: Keine alten Anmeldungen nach der Wiederherstellung
Bevor die wiederhergestellte Anwendung Anfragen annimmt, MUST alle vor der Wiederherstellung begonnenen Sitzungen und gemerkten Geräte sowie früher versendete Links zum Bestätigen und Zurücksetzen ungültig sein. Gespeicherte offene und gescheiterte Nachrichten sowie Vermerke über gescheiterte Registrierungen MUST verworfen sein. Dieser Schritt MUST Teil der Wiederherstellung und nicht abschaltbar sein. Scheitert er, MUST die Anwendung NOT starten. Passwörter, zweite Faktoren und Passkeys bleiben dabei unverändert.

##### Scenario: Alte Sitzung nach der Wiederherstellung
- **GIVEN** eine Person, die beim Erstellen der Sicherung angemeldet war
- **WHEN** die Sicherung wiederhergestellt wurde und sie ihre bisherige Sitzung verwendet
- **THEN** ist sie nicht angemeldet

##### Scenario: Alter Link nach der Wiederherstellung
- **GIVEN** ein vor der Sicherung versendeter Link zum Zurücksetzen
- **WHEN** jemand ihn nach der Wiederherstellung verwendet
- **THEN** wird er abgelehnt

##### Scenario: Gesicherte Nachrichten werden nicht versendet
- **GIVEN** eine Sicherung mit einer offenen und einer gescheiterten Nachricht
- **WHEN** sie wiederhergestellt wurde und die Anwendung läuft
- **THEN** wird keine der beiden versendet
- **AND** der Prüfbefehl der Zustellung meldet nichts

#### Requirement: Aufbewahrung der Sicherungen
Nach einer erfolgreichen Sicherung SHALL das System Sicherungen löschen, die älter als die Aufbewahrungsfrist sind (Standard 14 Tage, mindestens 1 Tag). Die neueste Sicherung MUST NOT gelöscht werden. Nach einem gescheiterten Lauf MUST nichts gelöscht werden. Dateien, die nicht als Sicherung dieser Anwendung erkennbar sind, MUST unberührt bleiben. Eine unzulässige Frist MUST zu einem Fehler führen, ohne etwas zu löschen.

##### Scenario: Abgelaufene Sicherungen werden gelöscht
- **GIVEN** Sicherungen innerhalb und außerhalb der Aufbewahrungsfrist
- **WHEN** eine neue Sicherung erfolgreich erstellt wurde
- **THEN** sind nur die abgelaufenen gelöscht

##### Scenario: Kein Aufräumen nach einem Fehlschlag
- **GIVEN** abgelaufene Sicherungen
- **WHEN** eine neue Sicherung scheitert
- **THEN** bleiben alle vorhandenen Sicherungen erhalten

##### Scenario: Andere Dateien bleiben erhalten
- **GIVEN** andere alte Dateien im Zielordner
- **WHEN** abgelaufene Sicherungen gelöscht werden
- **THEN** bleiben die anderen Dateien unverändert

##### Scenario: Unzulässige Aufbewahrungsfrist
- **GIVEN** eine Aufbewahrungsfrist unter einem Tag oder keine Zahl
- **WHEN** der Betrieb eine Sicherung erstellt
- **THEN** endet der Befehl mit einem Fehler
- **AND** es wird nichts gelöscht

#### Requirement: Prüfbefehl für die Sicherung
Das System SHALL einen Befehl bereitstellen, der die neueste Sicherung im Zielordner prüft. Er MUST mit Exitcode 0 enden, wenn sie gültig signiert, unversehrt und höchstens 26 Stunden alt ist, mit 1, wenn es keine Sicherung gibt oder die neueste zu alt, beschädigt oder nicht gültig signiert ist, und mit 2, wenn er selbst nicht prüfen kann. Das Alter MUST sich nach dem in der Signatur geschützten Zeitpunkt richten, nicht nach Angaben des Dateisystems. Liegt der Zeitpunkt in der Zukunft über eine kleine Abweichung der Uhren hinaus, MUST das als Fehler gelten. Die Ausgabe MUST Zeitpunkt oder Alter nennen und MUST NOT Inhalte oder Geheimnisse enthalten.

##### Scenario: Aktuelle Sicherung vorhanden
- **GIVEN** die neueste Sicherung ist unversehrt und höchstens 26 Stunden alt
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 0

##### Scenario: Sicherung ist zu alt
- **GIVEN** die neueste Sicherung ist älter als 26 Stunden, auch wenn ihre Datei neu kopiert wurde
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Noch keine Sicherung
- **GIVEN** der Zielordner enthält keine Sicherung
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Neueste Sicherung ist nicht vertrauenswürdig
- **GIVEN** die neueste Sicherung ist beschädigt, fremd signiert oder trägt einen Zeitpunkt in der Zukunft
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 1

##### Scenario: Zielordner ist nicht erreichbar
- **GIVEN** der Zielordner fehlt oder ist nicht lesbar
- **WHEN** der Betrieb die Sicherung prüft
- **THEN** endet der Befehl mit Exitcode 2

### MODIFIED Requirements
Keine.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
Keine sichtbaren Änderungen. Wer vor der Wiederherstellung angemeldet war, meldet sich neu an.

## 5. API & Backend Requirements
Keine neuen HTTP-Endpoints. Alles läuft als Befehl auf dem Server. Für alle neuen Container und Befehle gilt die Requirement „Eingeschränkte Container“. Die laufende API MUST NOT Zugriff auf die Schlüssel zum Signieren oder Entschlüsseln und auf den Zielordner erhalten. Die API MUST NOT zusätzliche Datenbankrechte erhalten.

## 7. Design (Technischer Ansatz)
Beim Planen mit Wegwerf-Containern ohne vorhandene Daten erprobt (2026-11-28); Einzelheiten stehen im Plan.

- **Werkzeuge:** nur das vorhandene Image `postgres:18.6` (`pg_dump`, `pg_restore`, GnuPG 2.4.7). Kein neues Paket oder Image.
- **GnuPG statt OpenSSL:** `openssl cms` hielt beim Entschlüsseln alles im Speicher (256 MiB Daten: etwa 1,1 GiB laut Containerzähler; 1 GiB scheiterte an 256 MiB Grenze). GnuPG schaffte 1 GiB hin und zurück mit höchstens etwa 18 MB.
- **Reihenfolge der Prüfung:** GnuPG gibt bei veränderten Daten schon Klartext aus, bevor es den Fehler meldet. Deshalb zuerst Signatur und Prüfsummen, dann ein vollständiger Probelauf des Entschlüsselns, erst dann Änderungen am Ziel.
- **Rechte:** Ein Container ohne Root und Capabilities liest die Schlüssel der Anwendung als Benutzer 1654. Ein neues Schlüssel-Volume ist nur beschreibbar, wenn es zuerst das API-Image eingehängt hat.
- **Datenbank:** `app_api` kann nicht sichern (kein Zugriff auf die Migrationstabelle). Eine Wiederherstellung mit `app_owner` in einer Transaktion ließ bei abgeschnittener oder abbrechender Quelle eine leere Datenbank zurück; vollständig gelang sie, und der Schemaschritt stellte die eingeschränkten Rechte wieder her.
- **Startsperre:** Die Wiederherstellung hinterlässt eine Markierung in der Datenbank. Solange sie unvollständig ist, scheitert der Schemaschritt. Ist sie vollständig, setzt der Schemaschritt Sitzungen und Nachrichten zurück und entfernt die Markierung in einer Transaktion. Die API startet nicht, solange die Markierung vorhanden ist.
- **Frische Sitzungen:** Ein Cookie wird erst nach dem Prüfintervall (höchstens 1 Minute) gegen den Security Stamp geprüft. Der Schemaschritt wartet deshalb nach einer Wiederherstellung gut eine Minute. Per Gegenprobe belegt: Ohne die Wartezeit wurde eine kurz vorher begonnene Sitzung akzeptiert.
- **Wofür die Startsperre der API zählt:** Vor dem ersten Schemaschritt hat die API ohnehin keine Datenbankrechte. Die Sperre schützt den Fall, dass der Schemaschritt während der Wartezeit abbricht.

**Haltepunkte:** Lässt sich eine Requirement nur mit einem weiteren Recht, einem Dienst als Root, einer zusätzlichen Linux Capability oder selbst gebauter Kryptografie erfüllen, wird vorher gefragt.

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-28-19-backup-restore.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt: Ohne ihn wird sein Test rot.
- [x] Sichern und Wiederherstellen sind im Betriebstest zwischen zwei getrennten Wegwerf-Umgebungen belegt.
- [x] Keine Schlüssel, Geheimnisse oder Sicherungen im Repository, in Images oder in Ausgaben.
- [x] Vorhandene lokale Daten bleiben unberührt; `aspire start` funktioniert weiter.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] README, `.env.example`, ADR und Checkliste beschreiben Schlüssel, Aufruf, Aufbewahrung, getrennte Sicherung der Zertifikate und Geheimnisse, Wiederherstellung samt Probe, Prüfliste für die Zeit danach und alle Grenzen.
- [x] Abnahme durch den User, danach Archivierung.
