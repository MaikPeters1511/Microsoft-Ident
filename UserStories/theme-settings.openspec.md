# Change: Einstellungsseite mit wählbaren Themes

> **Status:** in-progress (umgesetzt und getestet, Abnahme offen)
> Ablage: `UserStories/theme-settings.openspec.md` (nach Abschluss: `UserStories/archive/YYYY-MM-DD-theme-settings.openspec.md`)
> Baut auf `account-authentication.openspec.md` auf.

## 1. Proposal (Why & What)
- **Why:** Die Oberfläche hat nur einen Stil. Personen sollen das Aussehen nach ihrem Geschmack wählen können, ähnlich wie bei Bootswatch.
- **What Changes:**
  - Neue Seite **Einstellungen** für Darstellung (System, Hell, Dunkel) und Theme
  - Sechs eigene Themes, jedes mit heller und dunkler Fassung: Aurora (Standard), Schiefer, Wald, Abendrot, Beere, Kontrast
  - Das gewählte Theme wird im Konto gespeichert, für Besucher im Browser
- **Impact:** Capability `user-profile`, Bounded Context **Identity & Access**, Domain bis Web; eine Datenbank-Migration.
- **Nicht enthalten:** die Original-Themes von Bootswatch (für Bootstrap 5.3 gebaut, nicht für Bootstrap 6), eigene Farben oder ein Theme-Editor, Webschriften, Downloads.

**Begriffe (Ubiquitous Language):** *Darstellung* (System, Hell, Dunkel; im Code weiter `Theme`), *Theme* (Farben und Formen; im Code `ColorTheme`). Beide sind unabhängig voneinander.

## 2. User Stories
- Als Besucher möchte ich ein Theme wählen, damit mir die Oberfläche gefällt.
- Als Kontoinhaber möchte ich mein Theme auf allen Geräten wiederfinden.
- Als Person mit Seheinschränkung möchte ich, dass jedes Theme lesbar ist, und eines mit besonders klaren Kontrasten wählen können.

## 3. Requirements (Delta)

### ADDED Requirements

#### Requirement: Einstellungsseite
Das System SHALL eine Seite anbieten, auf der Darstellung und Theme gewählt werden. Sie MUST ohne Anmeldung erreichbar sein, über die Navigation verlinkt sein und die aktive Wahl kennzeichnen. Alle Wahlmöglichkeiten MUST per Tastatur bedienbar sein und einen verständlichen Namen haben.

##### Scenario: Einstellungsseite ohne Anmeldung
- **GIVEN** keine Sitzung
- **WHEN** ein Besucher die Einstellungsseite öffnet
- **THEN** sieht er die sechs Themes und die drei Darstellungen, die aktive Wahl ist gekennzeichnet

##### Scenario: Theme per Tastatur wählen
- **WHEN** eine Person nur mit der Tastatur ein anderes Theme auswählt
- **THEN** wird es angewendet

#### Requirement: Wählbare Themes
Das System SHALL die Themes Aurora, Schiefer, Wald, Abendrot, Beere und Kontrast anbieten; Standard ist Aurora. Eine Wahl MUST ohne Neuladen wirken. Es gilt in dieser Reihenfolge: Einstellung im Konto, lokale Wahl, Aurora. Ein neues Konto übernimmt das bei der Registrierung aktive Theme. Das Theme MUST die Darstellung nicht verändern. Unbekannte Werte MUST NOT gespeichert werden. Themes MUST NOT die Bedeutung der Farben für Erfolg, Warnung und Gefahr ändern und MUST NOT Schriften oder Dateien von fremden Servern laden. Jedes Theme MUST in Hell und Dunkel die Kontrastanforderungen nach WCAG 2.2 AA erfüllen.

##### Scenario: Theme wählen
- **WHEN** eine Person das Theme Wald wählt
- **THEN** wird die Oberfläche sofort im Theme Wald dargestellt
- **AND** die Wahl bleibt nach dem Neuladen erhalten

##### Scenario: Gewähltes Theme folgt dem Konto
- **GIVEN** im Konto ist das Theme Beere gespeichert
- **WHEN** der Inhaber sich auf einem anderen Gerät anmeldet
- **THEN** wird die Oberfläche im Theme Beere dargestellt

##### Scenario: Neues Konto übernimmt das aktive Theme
- **WHEN** ein Besucher sich registriert, während das Theme Abendrot aktiv ist
- **THEN** ist im neuen Konto das Theme Abendrot gespeichert

##### Scenario: Konto ohne eigene Theme-Wahl
- **GIVEN** ein Konto, für das nie ein Theme gewählt wurde
- **WHEN** der Inhaber seine Einstellungen abruft
- **THEN** ist das Theme Aurora

##### Scenario: Unbekanntes Theme
- **WHEN** für ein Konto ein unbekanntes Theme gespeichert werden soll
- **THEN** wird dies abgelehnt
- **AND** das bisherige Theme bleibt erhalten

##### Scenario: Theme und Darstellung sind unabhängig
- **GIVEN** die Darstellung Dunkel
- **WHEN** eine Person das Theme wechselt
- **THEN** bleibt die Darstellung dunkel

##### Scenario: Jedes Theme ist lesbar
- **WHEN** die Seiten in einem der Themes in Hell oder Dunkel dargestellt werden
- **THEN** meldet die automatische Prüfung keine Verstöße gegen den Mindestkontrast

### MODIFIED Requirements
Keine. „Theme-Umschaltung“ aus `account-authentication` (Darstellung System, Hell, Dunkel) gilt unverändert.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
- **Seite** `/settings`: zwei Gruppen (`fieldset` mit `legend`) aus Optionsfeldern, „Darstellung“ und „Theme“. Jedes Theme ist eine Kachel mit Name, Kurzbeschreibung und Vorschau; die Vorschau ist Schmuck (`aria-hidden`) und nutzt die echten Farben des Themes.
- **Navigation:** Eintrag „Einstellungen“ für alle, auch ohne Anmeldung. Der Umschalter für die Darstellung in der Kopfzeile bleibt.
- **Themes:**

| Code | DE | EN | Charakter |
|---|---|---|---|
| `aurora` | Aurora | Aurora | Verläufe Indigo bis Türkis, bewegter Hintergrund (heutiger Stil) |
| `slate` | Schiefer | Slate | ruhiges Blau, einfarbig |
| `forest` | Wald | Forest | gedecktes Grün, einfarbig |
| `sunset` | Abendrot | Sunset | warme Verläufe, große Rundungen |
| `berry` | Beere | Berry | Violett, Knöpfe in Pillenform |
| `contrast` | Kontrast | Contrast | Schwarzweiß, eckig, ohne Schmuck |

- **Bewegung:** Die Regel „Bewegung in der Oberfläche“ aus `account-authentication` gilt für alle Themes.
- **i18n / a11y:** alle Texte DE und EN; Statusfarben bleiben.

## 5. API & Backend Requirements
- **Domain:** Value `ColorTheme` mit den sechs Werten.
- **Endpoints:** `PUT /api/profile/preferences` und `GET /api/auth/me` bzw. `GET /api/profile` bekommen `colorTheme`. `POST /api/auth/register` nimmt optional `colorTheme` entgegen; Unbekanntes oder Fehlendes ergibt Aurora (wie bei der Darstellung).
- **PostgreSQL:** neue Spalte am Konto, Standard Aurora, neue Migration.

## 7. Design (Technischer Ansatz)
- Das Theme steht als `data-theme` am Wurzelelement. Jedes Theme setzt nur CSS-Variablen (Primärfarben von Bootstrap 6, Verläufe, Rundungen, Schmuck). Die Selektoren wirken auch auf Teilbäume, damit die Vorschaukacheln echt sind.
- `theme-init.js` setzt das lokale Theme vor dem ersten Rendern.
- **Verworfen:** Bootswatch (Bootstrap 5.3, ersetzt das gesamte CSS) und der Rückbau auf Bootstrap 5.

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-27-13-theme-settings.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Alle sechs Themes bestehen die Kontrastprüfung in Hell und Dunkel; Text auf Verläufen ist nachgerechnet.
- [x] Startbundle unter 500 kB; keine neuen Pakete.
- [x] OpenAPI und README aktualisiert.
- [ ] Abnahme durch den User, danach Archivierung.
