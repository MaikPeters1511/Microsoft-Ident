# Change: Konto löschen und Datenexport

> **Status:** archived (abgenommen am 2026-12-17; Requirements in [account-authentication](../specs/account-authentication.openspec.md) und [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-12-17-account-deletion-export.openspec.md`
> Baut auf [account-authentication](../specs/account-authentication.openspec.md), [user-profile](../specs/user-profile.openspec.md), [user-administration](../specs/user-administration.openspec.md) und [production-runtime](../specs/production-runtime.openspec.md) auf.

## 1. Proposal (Why & What)
- **Why:**
  - Inhaber können ihr Konto und ihre Daten heute nicht selbst entfernen. Nur eine Person mit Zugriff auf die Datenbank kann das, und diese Rechte hat im Zielbetrieb niemand vorgesehen.
  - Für einen echten Betrieb mit personenbezogenen Daten (Adresse, Name, Anmeldeverfahren) braucht es Auskunft und Löschung als Selbstbedienung. Die [Checkliste](../../docs/security/production-checklist.md) nennt das noch nicht; es fehlt aber für jeden Betrieb außerhalb des eigenen Netzes.
- **What Changes:**
  - Im Profil ein Abschnitt „Konto“ mit **Datenexport** (Download) und **Konto löschen** (Antrag mit 14 Tagen Bedenkzeit).
  - Ein Hintergrunddienst der API löscht fällige Konten.
  - Ein **Nachrichtenverlauf** (Art und Zeitpunkt je Konto) als Quelle für den Export.
  - Ein Prüfbefehl für den Betrieb.
- **Impact:** Domain (Löschfrist), Application, Infrastructure (zwei neue Tabellen, Hintergrunddienst), Api (drei Endpoints, ein Befehl), Angular (Profil, DE/EN), drei neue Nachrichten, Betriebshandbuch. Ein Schemaschritt. **Keine zusätzlichen Datenbankrechte:** Neue Tabellen erhalten laut [production-runtime](../specs/production-runtime.openspec.md) Lesen, Anfügen, Ändern und Löschen für die API, und das genügt.

**Entschieden vom Product Owner (2026-12-17):**
- Löschen **mit 14 Tagen Bedenkzeit.** In dieser Zeit ist das Konto nicht nutzbar, und die Löschung lässt sich widerrufen.
- Der Export enthält alle fachlichen Daten **und einen Nachrichtenverlauf**; der Verlauf ist neu und besteht nur aus Art und Zeitpunkt.
- Administratoren dürfen löschen, **außer sie wären der letzte Administrator.**

**Annahmen (mit der Zustimmung zur Spec zu bestätigen):**
- **Widerruf** geschieht über einen Link in der Nachricht **und** das Passwort, nie allein per Link (wie bei der Kontobestätigung).
- Der Antrag verlangt wie andere heikle Änderungen eine **höchstens 5 Minuten alte Anmeldung**, bei einem Konto mit Passkey oder 2FA zusätzlich eine **starke** (Passkey oder Passwort mit zweitem Faktor), und ein weiteres Bestätigen der Rückfrage; der Export ebenso. Ein Konto nur mit Passwort kann keine starke Anmeldung haben; für dieses genügt die frische.
- Die Löschung wird **nicht im Admin-Protokoll** vermerkt, weil sie keine Aktion eines Administrators ist. Das Log der Anwendung nennt nur die Kennung.
- Der Nachrichtenverlauf nimmt nur Nachrichten **zu einem Konto** auf, keine Adresse, keinen Text, keinen Link.

**Grenzen:**
- **Sicherungen** enthalten ein gelöschtes Konto, bis ihre Aufbewahrungsfrist abgelaufen ist.
- **Eine Wiederherstellung bringt Konten zurück, die nach der Sicherung gelöscht wurden.** Das Log der Anwendung nennt deren Kennungen; der Betrieb muss sie danach erneut löschen. Dafür gibt es in dieser Spec keinen Befehl; das Betriebshandbuch beschreibt den Ablauf und nennt die Lücke.
- Das **Admin-Protokoll** behält Einträge zu gelöschten Konten, nur mit der Kennung. Es ist nur ergänzbar, und die Kennung bezeichnet danach niemanden mehr.
- Die Löschung erfolgt **bis zu 1 Stunde nach Fälligkeit**, wenn die API läuft, und nach einem Ausfall sofort nach dem Start.
- Ein bereits ausgeliefertes **Exportdokument** liegt beim Empfänger; die Anwendung kann es nicht zurückholen.

**Nicht enthalten:** Löschen fremder Konten durch Administratoren; Anonymisieren statt Löschen; ein Befehl zum erneuten Löschen nach einer Wiederherstellung; Export in anderen Formaten als JSON; Benachrichtigung beim Export.

## 2. User Stories
- Als Kontoinhaber möchte ich mein Konto samt Daten löschen lassen, damit nichts von mir gespeichert bleibt.
- Als Kontoinhaber möchte ich eine versehentliche oder untergeschobene Löschung innerhalb von 14 Tagen widerrufen, damit ich mein Konto nicht verliere.
- Als Kontoinhaber möchte ich meine gespeicherten Daten herunterladen, damit ich weiß, was die Anwendung über mich hält.
- Als Betrieb möchte ich erfahren, wenn Löschungen ausbleiben, damit Zusagen an Betroffene eingehalten werden.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Löschung beantragen
Das System SHALL angemeldeten Inhabern anbieten, ihr Konto löschen zu lassen. Der Antrag MUST eine höchstens 5 Minuten alte Anmeldung verlangen, bei einem Konto mit Passkey oder 2FA eine starke, und die Oberfläche MUST vorher nachfragen. Mit dem Antrag MUST das Konto sofort ohne Sitzung und nicht mehr anmeldbar sein, und die Löschung MUST für den Zeitpunkt 14 Tage nach dem Antrag vorgemerkt werden. Der Inhaber MUST in seiner Sprache benachrichtigt werden; die Nachricht nennt den Zeitpunkt der Löschung und den Weg zum Widerruf. Ein zweiter Antrag MUST den Zeitpunkt nicht verschieben. Für ein Konto in der Löschfrist MUST jede Anmeldung, auch mit Passkey oder nach dem Zurücksetzen des Passworts, abgelehnt werden, **ohne** dass die Ablehnung erkennen lässt, dass das Konto in der Löschfrist ist. Administrative Aktionen wie Entsperren MUST die Löschfrist nicht berühren.

##### Scenario: Löschung beantragen
- **GIVEN** ein Inhaber mit einer frischen Anmeldung
- **WHEN** er die Löschung beantragt und bestätigt
- **THEN** ist er abgemeldet, und seine übrigen Sitzungen enden
- **AND** die Löschung ist für den Tag 14 Tage später vorgemerkt
- **AND** er erhält eine Nachricht mit dem Zeitpunkt und dem Weg zum Widerruf

##### Scenario: Antrag ohne frische Anmeldung
- **GIVEN** ein Inhaber, dessen Anmeldung länger als 5 Minuten zurückliegt
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt, und es ändert sich nichts

##### Scenario: Antrag ohne starke Anmeldung
- **GIVEN** ein Inhaber mit Passkey, der sich nur mit Passwort angemeldet hat
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt

##### Scenario: Antrag ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand die Löschung beantragt
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Rückfrage zum Löschen abbrechen
- **GIVEN** die Rückfrage zum Löschen ist offen
- **WHEN** der Inhaber abbricht
- **THEN** bleibt das Konto unverändert

##### Scenario: Anmelden in der Löschfrist
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** jemand sich mit dem richtigen Passwort oder dem Passkey anmeldet
- **THEN** wird die Anmeldung abgelehnt
- **AND** die Ablehnung ist von einer falschen Anmeldung nicht zu unterscheiden

##### Scenario: Zurückgesetztes Passwort hebt die Löschfrist nicht auf
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** der Inhaber sein Passwort zurücksetzt und sich anmelden will
- **THEN** wird die Anmeldung abgelehnt

##### Scenario: Zweiter Antrag verschiebt nichts
- **GIVEN** ein Konto, dessen Löschung schon vorgemerkt ist
- **WHEN** die Löschung erneut beantragt wird
- **THEN** bleibt der erste Zeitpunkt bestehen

##### Scenario: Entsperren hebt die Löschfrist nicht auf
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** ein Administrator das Konto entsperrt
- **THEN** bleibt die Löschung vorgemerkt, und das Konto lässt sich nicht anmelden

#### Requirement: Löschung widerrufen
Das System SHALL dem Inhaber ermöglichen, die Löschung bis zu ihrem Zeitpunkt zu widerrufen. Der Widerruf MUST sowohl den Link aus der Nachricht als auch das Passwort des Kontos verlangen und MUST NOT allein durch das Öffnen des Links geschehen. Fehlversuche MUST zur automatischen Sperre zählen. Der Link MUST nur einmal und nur bis zum Zeitpunkt der Löschung gelten und MUST nicht in gespeicherten Nachrichten stehen. Nach dem Widerruf MUST das Konto wie vor dem Antrag nutzbar sein, und der Inhaber MUST benachrichtigt werden. Frühere Sitzungen MUST beendet bleiben.

##### Scenario: Löschung widerrufen
- **GIVEN** ein Konto in der Löschfrist mit gültigem Link
- **WHEN** der Inhaber den Link öffnet und sein Passwort eingibt
- **THEN** ist die Löschung aufgehoben
- **AND** er kann sich wieder anmelden
- **AND** er erhält eine Nachricht darüber

##### Scenario: Widerrufslink ohne richtiges Passwort
- **GIVEN** ein Konto in der Löschfrist
- **WHEN** jemand den Link mit einem falschen Passwort verwendet
- **THEN** bleibt die Löschung vorgemerkt
- **AND** der Fehlversuch zählt zur automatischen Sperre

##### Scenario: Link zweimal verwendet
- **GIVEN** ein bereits verwendeter Widerrufslink
- **WHEN** er erneut verwendet wird
- **THEN** wird er abgelehnt

##### Scenario: Link nach dem Zeitpunkt
- **GIVEN** das Konto ist gelöscht
- **WHEN** der Widerrufslink verwendet wird
- **THEN** wird er abgelehnt, ohne zu verraten, ob die Adresse je ein Konto hatte

##### Scenario: Link verändert
- **WHEN** ein veränderter Link verwendet wird
- **THEN** wird er abgelehnt

##### Scenario: Link steht nicht in gespeicherten Nachrichten
- **GIVEN** die Nachricht zur Löschung ist noch nicht zugestellt
- **WHEN** die gespeicherten Nachrichten gelesen werden
- **THEN** enthalten sie den Widerrufslink nicht

#### Requirement: Löschung durchführen
Das System SHALL ein Konto zum Zeitpunkt der Löschung endgültig löschen. Dabei MUST in einer Transaktion alles entfernt werden, was zum Konto gehört: Anmeldedaten, Passkeys, Faktoren, Wiederherstellungscodes, Rollen, Profil, Nachrichtenverlauf, die Löschfrist selbst und alle noch nicht zugestellten Nachrichten an das Konto. Scheitert ein Teil, MUST alles bestehen bleiben und der nächste Lauf es erneut versuchen. Das **Admin-Protokoll** MUST unverändert bleiben. Danach MUST eine Abschlussnachricht an die bisherige Adresse gehen, die weder Daten noch Links enthält. Die Adresse MUST danach wieder frei für eine Registrierung sein. Das Log MUST nur die Kennung, nie die Adresse nennen. Die Löschung MUST nach einem Ausfall der API nach dem Start nachgeholt werden.

##### Scenario: Konto wird gelöscht
- **GIVEN** ein Konto, dessen Löschzeitpunkt erreicht ist
- **WHEN** der Dienst die fälligen Löschungen verarbeitet
- **THEN** existiert das Konto samt Passkeys, Faktoren, Profil und Verlauf nicht mehr
- **AND** keine noch offene Nachricht an das Konto bleibt gespeichert, außer der Abschlussnachricht

##### Scenario: Abschlussnachricht
- **WHEN** ein Konto gelöscht wurde
- **THEN** erhält die bisherige Adresse in der Sprache des Kontos eine Nachricht, dass das Konto gelöscht wurde
- **AND** sie enthält keinen Link und keine Kontodaten

##### Scenario: Admin-Protokoll bleibt
- **GIVEN** ein Konto mit Einträgen im Admin-Protokoll
- **WHEN** es gelöscht wird
- **THEN** bleiben die Einträge unverändert erhalten

##### Scenario: Adresse wieder frei
- **GIVEN** ein gelöschtes Konto
- **WHEN** jemand sich mit derselben Adresse registriert
- **THEN** entsteht ein neues Konto ohne Verbindung zum alten

##### Scenario: Löschen scheitert
- **GIVEN** ein fälliges Konto und ein Fehler beim Löschen
- **WHEN** der Dienst läuft
- **THEN** bleibt das Konto vollständig erhalten und nicht anmeldbar
- **AND** der nächste Lauf versucht es erneut

##### Scenario: Nachholen nach Ausfall
- **GIVEN** ein Konto, das während eines Ausfalls der API fällig wurde
- **WHEN** die API wieder läuft
- **THEN** wird es gelöscht

##### Scenario: Log enthält keine Adresse
- **WHEN** ein Konto gelöscht wird
- **THEN** nennt das Log nur seine Kennung

##### Scenario: Noch nicht fälliges Konto bleibt
- **GIVEN** ein Konto, dessen Frist noch läuft
- **WHEN** der Dienst läuft
- **THEN** bleibt es unverändert

#### Requirement: Letzter Administrator
Das System SHALL die Löschung eines Kontos mit der Rolle Administrator ablehnen, wenn danach kein bestätigter, nicht gesperrter Administrator bliebe, auch bei gleichzeitigen Anträgen. Zum Zeitpunkt der Löschung MUST dies erneut geprüft werden; bliebe sonst kein Administrator, MUST das Konto erhalten bleiben und nicht anmeldbar sein, und der Prüfbefehl des Betriebs MUST es melden.

##### Scenario: Letzter Administrator beantragt die Löschung
- **GIVEN** ein einziger Administrator
- **WHEN** er die Löschung beantragt
- **THEN** wird der Antrag abgelehnt

##### Scenario: Zwei Administratoren beantragen gleichzeitig
- **GIVEN** zwei Administratoren
- **WHEN** beide gleichzeitig die Löschung beantragen
- **THEN** wird höchstens einer angenommen

##### Scenario: Ein weiterer Administrator ist vorhanden
- **GIVEN** zwei Administratoren
- **WHEN** einer die Löschung beantragt
- **THEN** wird der Antrag angenommen

##### Scenario: Der andere Administrator ist inzwischen weg
- **GIVEN** ein Administrator in der Löschfrist, dessen Kollege inzwischen die Rolle verloren hat
- **WHEN** seine Löschung fällig wird
- **THEN** bleibt sein Konto erhalten
- **AND** der Prüfbefehl des Betriebs meldet das

#### Requirement: Datenexport
Das System SHALL angemeldeten Inhabern einen Download ihrer gespeicherten Daten als JSON anbieten. Der Export MUST dieselbe Anmeldung verlangen wie der Antrag (höchstens 5 Minuten alt, bei einem Konto mit Passkey oder 2FA stark). Er MUST enthalten: Adresse, Anzeigename, Sprache, Darstellung und Theme, Bestätigungsstatus, Rollen, Sperren, die Passkeys (Name, Zeitpunkt der Anlage), ob ein zweiter Faktor aktiv ist, die Einträge des Admin-Protokolls, die das Konto betreffen (Aktion, Zeitpunkt, ob als Ziel oder Akteur), und den Nachrichtenverlauf. Er MUST NOT enthalten: Passwort-Hash, Schlüssel des zweiten Faktors, Wiederherstellungscodes, Passkey-Schlüssel, Sicherheitsstempel, Kennungen anderer Konten. Die Antwort MUST als Datei ausgeliefert und nicht zwischengespeichert werden. Er MUST nur das eigene Konto betreffen und der Begrenzung der Anfragen unterliegen.

##### Scenario: Eigene Daten herunterladen
- **GIVEN** ein Inhaber mit einer frischen Anmeldung
- **WHEN** er den Export anfordert
- **THEN** erhält er eine JSON-Datei mit seinen Daten, Passkey-Namen, den betreffenden Protokolleinträgen und dem Nachrichtenverlauf

##### Scenario: Export enthält keine Geheimnisse
- **GIVEN** ein Konto mit Passwort, zweitem Faktor, Wiederherstellungscodes und Passkeys
- **WHEN** der Inhaber den Export anfordert
- **THEN** enthält die Datei weder Hash, noch Schlüssel, Codes, Stempel oder fremde Kennungen

##### Scenario: Export ohne frische Anmeldung
- **GIVEN** ein Inhaber, dessen Anmeldung länger als 5 Minuten zurückliegt
- **WHEN** er den Export anfordert
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Export ohne starke Anmeldung
- **GIVEN** ein Inhaber mit Passkey, der sich nur mit Passwort angemeldet hat
- **WHEN** er den Export anfordert
- **THEN** wird der Export abgelehnt

##### Scenario: Export ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand den Export anfordert
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Fremde Daten
- **GIVEN** zwei Konten
- **WHEN** das erste den Export anfordert
- **THEN** enthält er nichts vom zweiten

##### Scenario: Antwort wird nicht zwischengespeichert
- **WHEN** ein Export ausgeliefert wird
- **THEN** ist er als Datei gekennzeichnet und von der Zwischenspeicherung ausgenommen

##### Scenario: Zu viele Exporte
- **WHEN** der Export in kurzer Zeit sehr oft angefordert wird
- **THEN** werden weitere Anfragen vorübergehend abgelehnt

#### Requirement: Nachrichtenverlauf
Das System SHALL zu jeder zugestellten Nachricht, die zu einem Konto gehört, Art und Zeitpunkt der Zustellung beim Konto vermerken. Der Verlauf MUST weder Adresse noch Text noch Link noch andere Inhalte enthalten, MUST nur für den Export gelesen werden und MUST mit dem Konto gelöscht werden. Das Vermerken MUST die Zustellung nicht verzögern oder scheitern lassen; scheitert es, MUST nur das Log davon erfahren. Die Regel, dass eine zugestellte Nachricht selbst spätestens 1 Stunde nach der Zustellung nicht mehr gespeichert ist, gilt unverändert.

##### Scenario: Zugestellte Nachricht erscheint im Verlauf
- **GIVEN** ein Konto
- **WHEN** eine Nachricht zu diesem Konto zugestellt wurde
- **THEN** nennt der Verlauf Art und Zeitpunkt

##### Scenario: Verlauf enthält keine Inhalte
- **WHEN** der Verlauf gelesen wird
- **THEN** enthält er weder Adresse noch Text noch Link

##### Scenario: Zugestellte Nachricht bleibt weiterhin nicht gespeichert
- **WHEN** eine Nachricht zugestellt wurde
- **THEN** ist sie spätestens nach 1 Stunde nicht mehr gespeichert, der Verlauf bleibt

##### Scenario: Vermerken scheitert
- **GIVEN** die Datenbank lehnt den Eintrag in den Verlauf ab
- **WHEN** eine Nachricht zugestellt wird
- **THEN** gilt sie als zugestellt und wird nicht erneut versendet

##### Scenario: Verlauf endet mit dem Konto
- **GIVEN** ein Konto mit Verlauf
- **WHEN** es gelöscht wird
- **THEN** bleibt kein Eintrag des Verlaufs übrig

#### Requirement: Prüfbefehl für Löschungen
Das System SHALL dem Betrieb im Container der API einen Befehl bereitstellen. Er MUST mit Exitcode 0 enden, wenn nichts vorliegt, mit 1, wenn eine Löschung seit mehr als 1 Stunde überfällig ist oder ein Konto wegen des letzten Administrators nicht gelöscht werden konnte, und mit 2, wenn er selbst nicht prüfen kann. Die Ausgabe MUST Anzahl, Art und Alter nennen und MUST NOT Adressen, Kontokennungen oder Geheimnisse enthalten.

##### Scenario: Keine überfälligen Löschungen
- **GIVEN** nur Konten in laufender Frist
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 0

##### Scenario: Überfällige Löschung wird gemeldet
- **GIVEN** ein Konto, das seit mehr als 1 Stunde hätte gelöscht werden müssen
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1 und nennt Anzahl und Alter
- **AND** die Ausgabe enthält keine Adresse und keine Kennung

##### Scenario: Letzter Administrator wird gemeldet
- **GIVEN** ein Konto, das wegen des letzten Administrators nicht gelöscht wurde
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 1

##### Scenario: Prüfung der Löschungen ist nicht möglich
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Prüfbefehl aufruft
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe

### MODIFIED Requirements
Keine. „Dauerhafte Zustellung“ und „Eingeschränkte Datenbankkonten“ gelten unverändert; der Verlauf ist keine gespeicherte Nachricht, und die neuen Tabellen erhalten die vorhandenen Standardrechte.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
- Im Profil ein eigener Abschnitt „Konto“ mit zwei getrennten Bereichen: **Daten herunterladen** und **Konto löschen**. Löschen steht räumlich getrennt, mit Warnstufe und Erklärung (14 Tage, Widerruf, Nachricht).
- Rückfrage im vorhandenen Dialogmuster; nach dem Bestätigen führt die Oberfläche zur Anmeldung mit einer Meldung, dass die Löschung vorgemerkt ist.
- Seite zum Widerruf (Link): Passwortfeld, klare Rückmeldung bei Erfolg und Fehler; Fehlermeldungen verraten nichts über andere Konten.
- Alle Texte in DE und EN; Fokus, Ansage und Tastaturbedienung wie bei den übrigen Dialogen.

## 5. API & Backend Requirements
- `POST /api/account/deletion` (Antrag): nur mit Sitzung, Antiforgery-Nachweis und frischer Anmeldung (stark, wenn das Konto einen Passkey oder 2FA hat).
- `POST /api/account/deletion/cancel` (Widerruf): anonym, Link und Passwort, Begrenzung der Anfragen, Antiforgery-Nachweis.
- `GET /api/account/export`: nur mit Sitzung und frischer Anmeldung (stark, wenn das Konto einen Passkey oder 2FA hat).
- Befehl im Image der API wie `delivery-check`; Hintergrunddienst in der API, der stündlich fällige Löschungen verarbeitet.
- **Modelle:** drei neue Spalten am Konto (`DeletionRequestedAt`, `DeletionDueAt`, `DeletionId`; wie schon `BlockedAt`) und die Tabelle `MessageHistory` (Konto, Art, Zeitpunkt). Ohne Adresse und ohne Klartext-Geheimnisse.
- Neue Nachrichtenarten **nur am Ende** von `AccountMailKind`: Löschung vorgemerkt, Löschung widerrufen, Konto gelöscht.

## 7. Design (Technischer Ansatz)
- Die Löschfrist ist ein eigener Zustand mit Zeitpunkt, **nicht** die automatische oder administrative Sperre, damit weder ein Ablauf der Sperre noch ein Entsperren sie aufhebt. Sie wird bei jeder Anmeldung geprüft und lässt sich nicht vom Zurücksetzen des Passworts umgehen.
- Die Ablehnung für ein Konto in der Löschfrist nutzt dieselbe Antwort und dieselbe Mindestdauer wie jede andere abgelehnte Anmeldung ([account-authentication](../specs/account-authentication.openspec.md)).
- Beim Planen ist zu klären: wie der Widerrufslink 14 Tage gültig bleibt, ohne in gespeicherten Nachrichten zu stehen (Vorschlag: ein mit Data Protection erzeugter, bis zur Fälligkeit gültiger Wert, der nur die Kennung der Löschung enthält; gespeichert wird nichts, der Link entsteht erst bei der Zustellung); wie der letzte Administrator bei gleichzeitigen Anträgen mit der vorhandenen Zeilensperre geschützt wird; und wie der Dienst die Löschung in einer Transaktion über die Identity-Tabellen und die wartenden Nachrichten ausführt.

## 8. Tasks
Werden nach Zustimmung zur Spec in einem Plan unter `docs/superpowers/plans/` festgelegt.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt; Gegenproben nur in einer Kopie des Repositorys.
- [x] Betriebshandbuch beschreibt Prüfbefehl, Wiederherstellung gelöschter Konten und die Grenzen; der Test zum Handbuch erfasst den Befehl.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] Vorhandene lokale Daten bleiben unberührt; Prüfung nur mit Kopie oder Wegwerf-Datenbank.
- [x] Abnahme durch den User, danach Archivierung.
