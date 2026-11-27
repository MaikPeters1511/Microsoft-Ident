# Change: Einstellungsseite nur nach der Anmeldung

> **Status:** archived (abgenommen am 2026-11-27; Requirements in [user-profile](../specs/user-profile.openspec.md))
> Ablage: `UserStories/archive/2026-11-27-settings-signed-in.openspec.md`
> Ändert `specs/user-profile.openspec.md`.

## 1. Proposal (Why & What)
- **Why:** Der Product Owner möchte, dass die Einstellungsseite nur nach dem Anmelden erreichbar ist (2026-11-27).
- **What Changes:** **BREAKING:** `/settings` und der Menüpunkt „Einstellungen“ gibt es nur noch mit Anmeldung. Besucher können kein Theme mehr wählen.
- **Impact:** Capability `user-profile`, nur Web.
- **Unverändert:** Sprache und Darstellung bleiben in der Kopfzeile auch ohne Anmeldung wählbar. Das zuletzt verwendete Theme bleibt nach dem Abmelden in diesem Browser aktiv; ein dort registriertes Konto übernimmt es. Ohne frühere Wahl gilt Aurora.

## 2. User Stories
- Als Kontoinhaber möchte ich Darstellung und Theme nach dem Anmelden auf einer eigenen Seite wählen.

## 3. Requirements (Delta)

### MODIFIED Requirements

#### Requirement: Einstellungsseite
Das System SHALL angemeldeten Inhabern eine Seite anbieten, auf der Darstellung und Theme gewählt werden. Sie MUST über die Navigation verlinkt sein und die aktive Wahl kennzeichnen. Alle Wahlmöglichkeiten MUST per Tastatur bedienbar sein und einen verständlichen Namen haben. Ohne Anmeldung MUST NOT der Menüpunkt erscheinen; wer die Seite direkt öffnet, MUST zur Anmeldung geführt werden und danach auf die Einstellungsseite gelangen.

##### Scenario: Einstellungsseite nur mit Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** ein Besucher die Einstellungsseite öffnet
- **THEN** sieht er die Anmeldung statt der Einstellungen
- **AND** nach dem Anmelden sieht er die Einstellungsseite

##### Scenario: Theme per Tastatur wählen
- **WHEN** eine Person nur mit der Tastatur ein anderes Theme auswählt
- **THEN** wird es angewendet

Ersetztes Scenario: Einstellungsseite ohne Anmeldung

### ADDED / REMOVED Requirements
Keine.

## 4. UI/UX Requirements
- **Navigation:** Eintrag „Einstellungen“ nur für Angemeldete. Die Umschalter in der Kopfzeile bleiben für alle.
- **i18n:** Der Hinweistext der Seite sagt in DE und EN, dass die Wahl im Konto gespeichert wird.

## 7. Design
Die Route `settings` bekommt den vorhandenen `authGuard` (nur Bedienung; das Speichern im Konto ist bereits auf dem Server geschützt). Bis zur Archivierung steht das alte Scenario noch in der Capability-Spec; die Zeile „Ersetztes Scenario“ nimmt es aus der Abdeckungsprüfung.

## 8. Tasks
- [x] Tests anpassen (zuerst rot)
- [x] Route, Navigation, Hinweistext
- [x] README

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] README aktualisiert.
- [x] Abnahme durch den User, danach Archivierung.
