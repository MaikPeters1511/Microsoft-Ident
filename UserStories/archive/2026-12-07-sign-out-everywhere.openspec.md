# Change: Überall abmelden

> **Status:** archived (abgenommen am 2026-12-07; Requirements in [account-authentication](../specs/account-authentication.openspec.md) und [production-runtime](../specs/production-runtime.openspec.md))
> Ablage: `UserStories/archive/2026-12-07-sign-out-everywhere.openspec.md`
> Baut auf [account-authentication](../specs/account-authentication.openspec.md) und [production-runtime](../specs/production-runtime.openspec.md) auf.

## 1. Proposal (Why & What)
- **Why:**
  - Nach einem verlorenen Gerät oder einer vergessenen Anmeldung kann man andere Sitzungen heute nur beenden, indem man das Passwort ändert.
  - Bei einem Sicherheitsvorfall kann der Betrieb nicht alle Sitzungen auf einmal beenden. Das [Betriebshandbuch](../../docs/betrieb/handbuch.md) nennt das als Lücke.
- **What Changes:** Eine Aktion „Überall abmelden“ im Profil und ein Befehl für den Betrieb, der die Sitzungen aller Konten beendet.
- **Impact:** Application, Infrastructure, Api (ein neuer Endpoint, ein neuer Befehl), Angular (Profil, DE/EN), eine neue Nachricht, Betriebshandbuch. Kein Schemaschritt, keine neuen Datenbankrechte.

**Entschieden vom Product Owner (2026-12-07):**
- „Überall abmelden“ beendet **jede** Sitzung des Kontos, **auch die aktuelle**.
- Der Kontoinhaber bekommt danach eine **Nachricht**.

**Annahmen (mit der Zustimmung zum Plan bestätigt):**
- **Rückfrage:** Vor dem Abmelden fragt die Oberfläche nach.
- **Keine erneute Anmeldung nötig:** Die Aktion schützt nur. Wer eine fremde Sitzung hat, kann damit höchstens den Inhaber abmelden, der davon durch die Nachricht erfährt.
- **Befehl für den Betrieb:** Er verschickt **keine** Nachrichten; der Betrieb informiert selbst. Er wird **nicht** im Admin-Protokoll der Anwendung vermerkt, weil dort nur Aktionen von Administratoren stehen.

**Grenzen:**
- Eine beendete Sitzung kann nichts mehr ändern, **aber noch bis zu 1 Minute lang lesen.** So verhält sich die Anwendung auch beim Passwortwechsel.
- Früher versendete Links zum Bestätigen und Zurücksetzen verfallen mit. Wer gerade einen braucht, muss ihn neu anfordern.
- Wer Passwort, zweiten Faktor oder Passkey besitzt, kann sich sofort wieder anmelden. „Überall abmelden“ ersetzt bei einem Verdacht **nicht** das Ändern der Anmeldeverfahren.

**Nicht enthalten:** eine Liste der Sitzungen oder Geräte; einzelne Sitzungen beenden; eine entsprechende Aktion in der Benutzerverwaltung (ein Konto zu sperren beendet dessen Sitzungen bereits); Ändern von Passwörtern oder Faktoren.

## 2. User Stories
- Als Kontoinhaber möchte ich mich auf allen Geräten abmelden, damit ein verlorenes Gerät keinen Zugang mehr hat.
- Als Betrieb möchte ich bei einem Sicherheitsvorfall alle Sitzungen auf einmal beenden.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Überall abmelden
Das System SHALL angemeldeten Inhabern anbieten, alle Sitzungen ihres Kontos zu beenden, einschließlich der aktuellen. Danach MUST jede vorher begonnene Sitzung nichts mehr ändern können und innerhalb von 1 Minute auch nicht mehr lesen. Eine begonnene, noch nicht abgeschlossene Anmeldung mit zweitem Faktor und vorher versendete Links zum Bestätigen oder Zurücksetzen MUST ungültig sein. Passwort, zweiter Faktor, Wiederherstellungscodes und Passkeys MUST unverändert bleiben, ebenso die Sitzungen anderer Konten. Der Inhaber MUST in seiner Sprache benachrichtigt werden. Die Oberfläche MUST vorher nachfragen; die Aktion MUST per Tastatur bedienbar sein.

##### Scenario: Überall abmelden beendet jede Sitzung
- **GIVEN** ein Konto ist auf zwei Geräten angemeldet
- **WHEN** der Inhaber auf einem davon „überall abmelden“ bestätigt
- **THEN** ist dieses Gerät sofort abgemeldet
- **AND** das andere ist innerhalb von 1 Minute abgemeldet

##### Scenario: Beendete Sitzung kann nichts mehr ändern
- **GIVEN** ein Konto ist auf zwei Geräten angemeldet
- **WHEN** der Inhaber sich überall abmeldet und das andere Gerät sofort etwas ändern will
- **THEN** wird die Änderung abgelehnt

##### Scenario: Anmeldeverfahren bleiben nach dem Abmelden erhalten
- **GIVEN** ein Konto mit zweitem Faktor und Passkey
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** kann er sich mit Passwort und demselben zweiten Faktor oder mit seinem Passkey wieder anmelden

##### Scenario: Begonnene Anmeldung verfällt
- **GIVEN** auf einem Gerät ist nach dem richtigen Passwort der zweite Faktor noch offen
- **WHEN** der Inhaber sich auf einem anderen Gerät überall abmeldet
- **THEN** beginnt auf dem ersten Gerät mit einem gültigen Code keine Sitzung

##### Scenario: Link zum Zurücksetzen verfällt mit
- **GIVEN** ein unbenutzter Link zum Zurücksetzen des Passworts
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** wird der Link abgelehnt

##### Scenario: Nachricht über das Abmelden auf allen Geräten
- **WHEN** der Inhaber sich überall abmeldet
- **THEN** erhält er eine Nachricht darüber in seiner Sprache

##### Scenario: Andere Konten bleiben angemeldet
- **GIVEN** zwei angemeldete Konten
- **WHEN** eines sich überall abmeldet
- **THEN** bleibt das andere angemeldet

##### Scenario: Überall abmelden ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** jemand „überall abmelden“ aufruft
- **THEN** wird die Anfrage abgelehnt

##### Scenario: Rückfrage abbrechen
- **GIVEN** die Rückfrage zu „überall abmelden“ ist offen
- **WHEN** der Inhaber abbricht
- **THEN** bleiben alle Sitzungen bestehen

#### Requirement: Alle Sitzungen durch den Betrieb beenden
Das System SHALL dem Betrieb im Container der API einen Befehl bereitstellen, der die Sitzungen aller Konten beendet, mit derselben Wirkung wie oben. Er MUST alle Konten oder keines erfassen und die Anzahl nennen, aber MUST NOT Adressen, Kennungen oder Geheimnisse ausgeben. Er MUST mit Exitcode 0 enden, wenn er gewirkt hat, und sonst mit 2, ohne etwas zu ändern. Er MUST mit den vorhandenen Datenbankrechten der API auskommen und NOT über das Netz erreichbar sein. Passwörter, Faktoren, Passkeys und Sperren bleiben unverändert.

##### Scenario: Betrieb beendet alle Sitzungen
- **GIVEN** mehrere angemeldete Konten im Zielbetrieb
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** ist innerhalb von 1 Minute niemand mehr angemeldet
- **AND** die Ausgabe nennt nur die Anzahl der Konten
- **AND** eine neue Anmeldung gelingt

##### Scenario: Sitzungen lassen sich nicht beenden
- **GIVEN** die Datenbank ist nicht erreichbar
- **WHEN** der Betrieb den Befehl ausführt
- **THEN** endet er mit Exitcode 2 ohne Geheimnisse in der Ausgabe

### MODIFIED Requirements
Keine. „Sitzung und geschützte Bereiche“ gilt unverändert.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
- Im Profil ein eigener Abschnitt mit kurzer Erklärung und einem Knopf; danach Rückfrage im vorhandenen Dialogmuster.
- Nach dem Bestätigen führt die Oberfläche zur Anmeldung und sagt, dass man überall abgemeldet wurde.
- Alle Texte in DE und EN; Fokus und Ansage wie bei den übrigen Dialogen.

## 5. API & Backend Requirements
- Ein `POST` unter `/api/auth`, nur mit Sitzung und Antiforgery-Nachweis.
- Der Befehl läuft im Image der API wie `delivery-check`.

## 7. Design (Technischer Ansatz)
Ein neuer Security Stamp je Konto beendet Sitzungen, offene zweite Faktoren und Links; die Mechanik wird schon bei Passwortwechsel, Sperre und Wiederherstellung genutzt. Anders als nach einer Wiederherstellung läuft die API weiter, deshalb gilt die Minute für lesende Anfragen. Beim Planen ist zu klären, wie die Nachricht dauerhaft zugestellt wird wie die übrigen und wie der Befehl alle Konten in einem Schritt erfasst.

## 8. Tasks
Siehe `docs/superpowers/plans/2026-12-07-21-sign-out-everywhere.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Jeder neue Schutz ist per Gegenprobe belegt; Gegenproben nur in einer Kopie des Repositorys.
- [x] Betriebshandbuch beschreibt den Befehl und führt die Lücke nicht mehr; der Test zum Handbuch erfasst ihn.
- [x] `scripts/verify.sh` läuft vollständig grün.
- [x] Vorhandene lokale Daten bleiben unberührt.
- [x] Abnahme durch den User, danach Archivierung.
