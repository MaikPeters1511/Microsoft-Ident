# Capability: user-profile

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quellen: [theme-settings](../archive/2026-11-27-theme-settings.openspec.md) und [settings-signed-in](../archive/2026-11-27-settings-signed-in.openspec.md), beide abgenommen am 2026-11-27.
> Profilseite, Sprache und Darstellung (Hell, Dunkel, System) stammen aus [account-authentication](../archive/2026-11-28-account-authentication.openspec.md), abgenommen am 2026-11-28. Anmeldung und Passwort stehen in [account-authentication](account-authentication.openspec.md).

**Begriffe:** *Darstellung* (System, Hell, Dunkel; im Code `Theme`), *Theme* (Farben und Formen; im Code `ColorTheme`). Beide sind unabhängig voneinander.

## Requirements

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

## UI/UX

- **Seite** `/settings`: zwei Gruppen (`fieldset` mit `legend`) aus Optionsfeldern, „Darstellung“ und „Theme“. Jedes Theme ist eine Kachel mit Name, Kurzbeschreibung und Vorschau; die Vorschau ist Schmuck (`aria-hidden`) und nutzt die echten Farben des Themes.
- **Navigation:** Eintrag „Einstellungen“ nur für Angemeldete. Die Umschalter für Sprache und Darstellung in der Kopfzeile bleiben für alle.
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

#### Requirement: Profilseite
Das System SHALL angemeldeten Inhabern eine Profilseite bereitstellen, die E-Mail-Adresse und Rollen anzeigt und die Einstellungen Anzeigename, Sprache, Theme, Passwort, 2FA und Passkeys bündelt. Inhaber MUST ausschließlich ihr eigenes Profil sehen und ändern. Der Anzeigename ist optional und höchstens 50 Zeichen lang.

##### Scenario: Profil ansehen
- **GIVEN** eine gültige Sitzung
- **WHEN** der Inhaber sein Profil öffnet
- **THEN** sieht er seine E-Mail-Adresse, Rollen und Einstellungen

##### Scenario: Anzeigenamen ändern
- **WHEN** der Inhaber einen gültigen Anzeigenamen speichert
- **THEN** wird dieser in der Oberfläche verwendet

##### Scenario: Anzeigename zu lang
- **WHEN** der Inhaber mehr als 50 Zeichen speichern will
- **THEN** wird die Änderung abgelehnt und der bisherige Name bleibt

#### Requirement: Sprachumschaltung
Das System SHALL alle Oberflächentexte und Nachrichten in Deutsch und Englisch bereitstellen und die Sprache zur Laufzeit umschaltbar machen. Es gilt in dieser Reihenfolge: Einstellung im Konto, lokale Wahl, Browsersprache, Deutsch. Nachrichten an bestehende Konten MUST die im Konto gespeicherte Sprache verwenden. Ein neues Konto übernimmt die bei der Registrierung aktive Sprache.

##### Scenario: Sprache als Besucher wechseln
- **GIVEN** die Oberfläche ist deutsch
- **WHEN** ein Besucher Englisch wählt
- **THEN** erscheinen alle Texte auf Englisch und die Wahl bleibt beim nächsten Besuch erhalten

##### Scenario: Sprache folgt dem Konto
- **GIVEN** im Konto ist Englisch gespeichert
- **WHEN** der Inhaber sich auf einem Gerät mit deutscher Wahl anmeldet
- **THEN** erscheint die Oberfläche auf Englisch
- **AND** Nachrichten an ihn sind englisch

#### Requirement: Theme-Umschaltung
Das System SHALL die Themes Hell, Dunkel und System anbieten, Standard ist System. Die Wahl MUST ohne Neuladen wirken, für Besucher lokal und für angemeldete Inhaber im Konto gespeichert werden. Es gilt in dieser Reihenfolge: Einstellung im Konto, lokale Wahl, System. Ein neues Konto übernimmt die bei der Registrierung aktive Wahl. Beide Darstellungen MUST die Kontrastanforderungen nach WCAG 2.2 AA anstreben.

> Die davon unabhängige Wahl von Farben und Formen (*Theme*) beschreibt user-profile (diese Datei, „Einstellungsseite“ und „Wählbare Themes“). Hier ist mit „Theme“ die Darstellung gemeint.

##### Scenario: Theme wechseln
- **WHEN** ein Benutzer Dunkel wählt
- **THEN** wird die Oberfläche sofort dunkel dargestellt
- **AND** die Wahl bleibt nach dem Neuladen erhalten

##### Scenario: Systemeinstellung folgen
- **GIVEN** die Wahl System
- **WHEN** das Betriebssystem auf Dunkel wechselt
- **THEN** wechselt die Oberfläche mit

##### Scenario: Theme folgt dem Konto
- **GIVEN** im Konto ist Dunkel gespeichert
- **WHEN** der Inhaber sich auf einem anderen Gerät anmeldet
- **THEN** wird die Oberfläche dunkel dargestellt
