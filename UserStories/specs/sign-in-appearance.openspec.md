# Capability: sign-in-appearance

> Dauerhafte Spec. Sie enthält die abgenommenen Requirements; Änderungen kommen als neue Change-Spec nach `UserStories/`.
> Quelle: [sign-in-aurora-effect](../archive/2026-11-27-sign-in-aurora-effect.openspec.md), abgenommen am 2026-11-27.
> Themes stehen in [user-profile](user-profile.openspec.md). Anmeldung, Registrierung und die Regel „Bewegung in der Oberfläche“ stehen bis zu ihrer Abnahme in [account-authentication](../account-authentication.openspec.md).

## Requirements

#### Requirement: Nordlicht-Hintergrund
Das System SHALL auf den Seiten Anmelden und Registrieren in den Themes Aurora, Abendrot und Beere hinter der Karte ein Nordlicht in den Farben des Themes darstellen, in Hell und Dunkel. Der Effekt ist Schmuck: Er MUST NOT Informationen tragen, Eingaben annehmen oder für Screenreader erscheinen. Text MUST NOT direkt auf dem Effekt stehen; die Karte bleibt deckend. In den Themes Schiefer, Wald und Kontrast MUST der Effekt entfallen. Ein Wechsel von Theme oder Darstellung MUST ohne Neuladen wirken.

##### Scenario: Nordlicht beim Anmelden und Registrieren
- **GIVEN** das Theme Aurora
- **WHEN** ein Besucher die Seite zum Anmelden oder zum Registrieren öffnet
- **THEN** sieht er hinter der Karte das Nordlicht
- **AND** die Bedienung der Seite ist unverändert

##### Scenario: Ruhiges Theme ohne Nordlicht
- **GIVEN** eines der Themes Schiefer, Wald oder Kontrast
- **WHEN** ein Besucher die Seite zum Anmelden öffnet
- **THEN** wird kein Nordlicht dargestellt

##### Scenario: Nordlicht folgt Theme und Darstellung
- **GIVEN** die geöffnete Seite zum Anmelden mit Nordlicht
- **WHEN** die Person das Theme oder die Darstellung wechselt
- **THEN** passt sich das Nordlicht ohne Neuladen an

#### Requirement: Sparsame Bewegung des Nordlichts
Die Bewegung SHALL nach höchstens 5 Sekunden enden und als Standbild stehen bleiben; danach MUST NOT weiter gezeichnet werden. Ein neues Zeichnen wegen geänderter Fenstergröße, Theme oder Darstellung MUST ein Standbild ergeben und die Bewegung nicht neu starten. Bei der Systemeinstellung „Bewegung reduzieren“ MUST von Anfang an nur ein Standbild erscheinen, auch wenn die Einstellung während der Bewegung eingeschaltet wird. Verlässt die Person die Seite, MUST der Effekt vollständig beendet werden. Die Regel „Bewegung in der Oberfläche“ aus `account-authentication` gilt unverändert.

##### Scenario: Nordlicht kommt zur Ruhe
- **WHEN** die Seite zum Anmelden 5 Sekunden lang geöffnet ist
- **THEN** steht das Nordlicht still und wird nicht weiter gezeichnet

##### Scenario: Nordlicht bei reduzierter Bewegung
- **GIVEN** im Betriebssystem ist „Bewegung reduzieren“ eingestellt
- **WHEN** die Seite zum Anmelden geöffnet wird
- **THEN** ist das Nordlicht ein Standbild

##### Scenario: Nordlicht endet beim Verlassen der Seite
- **GIVEN** die Seite zum Anmelden mit Nordlicht
- **WHEN** die Person eine Seite ohne Nordlicht öffnet
- **THEN** wird nicht weiter gezeichnet und die Grafikressourcen sind freigegeben

#### Requirement: Anmelden funktioniert immer
Kann das Nordlicht nicht dargestellt werden (keine Grafikunterstützung, Fehler beim Aufbau oder Verlust der Grafikverbindung), SHALL der bisherige Hintergrund des Themes erscheinen. Die Person MUST NOT eine Fehlermeldung sehen, und Anmelden und Registrieren MUST vollständig funktionieren.

##### Scenario: Gerät ohne Grafikunterstützung
- **GIVEN** ein Browser, der den Effekt nicht darstellen kann
- **WHEN** eine Person die Seite zum Anmelden öffnet
- **THEN** sieht sie den bisherigen Hintergrund ohne Fehlermeldung
- **AND** sie kann sich anmelden

##### Scenario: Grafikverbindung geht verloren
- **GIVEN** die Seite zum Anmelden mit Nordlicht
- **WHEN** die Grafikverbindung verloren geht
- **THEN** erscheint der bisherige Hintergrund

## UI/UX

- **Bild:** zwei bis drei weiche, senkrecht strukturierte Lichtbänder, die langsam wehen und am Ende sanft auslaufen (abbremsen, kein harter Stopp). Das Standbild muss auch für sich gut aussehen.
- **Farben:** aus dem aktiven Theme abgeleitet; in Hell zart auf hellem Grund, in Dunkel leuchtend auf dunklem Grund.
- **Lage:** füllt den sichtbaren Bereich hinter allen Inhalten; Kopfzeile und Karte bleiben deckend.
- **Handy:** auch bei 320 px ohne seitliches Scrollen.
- **a11y:** `aria-hidden`, nicht fokussierbar, nimmt keine Klicks an. Keine neuen sichtbaren Texte, daher keine neuen Übersetzungen.
