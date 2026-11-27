# Change: Nordlicht-Effekt auf den Seiten zum Anmelden und Registrieren

> **Status:** in-progress (umgesetzt und getestet, Abnahme offen)
> Ablage: `UserStories/sign-in-aurora-effect.openspec.md` (nach Abschluss: `UserStories/archive/YYYY-MM-DD-sign-in-aurora-effect.openspec.md`)
> Baut auf `account-authentication.openspec.md` und `specs/user-profile.openspec.md` auf.

## 1. Proposal (Why & What)
- **Why:** Anmelden und Registrieren sind der erste Eindruck. Sie sollen einen auffälligen, hochwertigen Hintergrund bekommen. Vorbild sind die Effekte von shaders.com.
- **What Changes:**
  - Hinter der Karte auf **Anmelden** (einschließlich zweitem Faktor) und **Registrieren** erscheint ein Nordlicht: weiche, wehende Lichtbänder in den Farben des Themes.
  - Es bewegt sich höchstens 5 Sekunden und bleibt dann als Standbild stehen.
- **Impact:** nur Web (Presentation). Keine Änderung an Domain, API oder Datenbank.
- **Nicht enthalten:** das Paket `shaders` oder anderer Code von shaders.com, neue Pakete oder Downloads, Reaktion auf die Maus, Dauerschleife mit Pausenknopf, ein Schalter in den Einstellungen, andere Seiten.

**Entscheidungen des Product Owners (2026-11-27):** eigener Shader statt des Pakets `shaders`; Effekt Nordlicht; 5 Sekunden, dann Standbild.

**Vom Product Owner mit der Zustimmung zum Plan bestätigt (2026-11-27):**
- Den Effekt gibt es in den Themes mit Hintergrundschmuck: **Aurora, Abendrot, Beere**. Schiefer, Wald und Kontrast bleiben ruhig.
- Die Seiten zum Zurücksetzen des Passworts und zum Bestätigen der E-Mail-Adresse behalten den heutigen Hintergrund.

## 2. User Stories
- Als Besucher möchte ich beim Anmelden und Registrieren einen schönen, lebendigen Hintergrund sehen, damit die Anwendung hochwertig wirkt.
- Als Person, die Bewegung stört, möchte ich nichts Bewegtes sehen, wenn ich das im Betriebssystem eingestellt habe.
- Als Person mit älterem Gerät möchte ich mich auch dann anmelden können, wenn der Effekt nicht dargestellt werden kann.

## 3. Requirements (Delta)

### ADDED Requirements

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

### MODIFIED Requirements
Keine.

### REMOVED Requirements
Keine.

## 4. UI/UX Requirements
- **Bild:** zwei bis drei weiche, senkrecht strukturierte Lichtbänder, die langsam wehen und am Ende sanft auslaufen (abbremsen, kein harter Stopp). Das Standbild muss auch für sich gut aussehen.
- **Farben:** aus dem aktiven Theme abgeleitet; in Hell zart auf hellem Grund, in Dunkel leuchtend auf dunklem Grund.
- **Lage:** füllt den sichtbaren Bereich hinter allen Inhalten; Kopfzeile und Karte bleiben deckend.
- **Handy:** auch bei 320 px ohne seitliches Scrollen.
- **a11y:** `aria-hidden`, nicht fokussierbar, nimmt keine Klicks an. Keine neuen sichtbaren Texte, daher keine neuen Übersetzungen.

## 5. API & Backend Requirements
Keine.

## 7. Design (Technischer Ansatz)
- Eine Angular-Komponente mit einem `canvas` und **WebGL**, ohne Bibliothek. Der Shader-Code wird selbst geschrieben; von shaders.com wird nichts übernommen.
- Die Farben kommen aus CSS-Variablen in `_themes.scss`. Ein Theme ohne diese Variablen hat keinen Effekt.
- Die Komponente sitzt in der App-Hülle, erscheint nur auf den beiden Routen und wird erst dort nachgeladen; beim Wechsel zwischen ihnen beginnt die Bewegung nicht neu. Zeichenauflösung begrenzt (Gerätepixel höchstens 1,5-fach); in einem verdeckten Tab wird nicht gezeichnet, und die 5 Sekunden laufen nach der Uhr weiter.
- Der bisherige CSS-Hintergrund bleibt als Rückfall bestehen und wird erst ausgeblendet, wenn das erste Bild gezeichnet ist.
- Die vorhandene Prüfung „Bewegung endet von selbst“ sieht Zeichnungen auf einem `canvas` nicht. Die Komponente zeigt deshalb ihren Zustand an (`moving`, `still`, `off` in Themes ohne Effekt, `unavailable`); die Browsertests prüfen zusätzlich, dass sich das Bild nach dem Ende nicht mehr ändert.
- Zeitsteuerung und Zustände werden getrennt vom Zeichnen gebaut, damit sie ohne Grafikkarte testbar sind.
- **Verworfen:** Paket `shaders` (Fremdcode auf der Passwortseite, Telemetrie standardmäßig an, benötigt WebGPU), Dauerschleife mit Pausenknopf, reines CSS (nicht der gewünschte Effekt).

## 8. Tasks
Siehe `docs/superpowers/plans/2026-11-27-14-sign-in-aurora.md`.

## 9. Acceptance Criteria (DoD)
- [x] Jedes Scenario ist durch einen automatisierten Test abgedeckt und grün.
- [x] Keine neuen Pakete; keine Anfragen an fremde Server; Startbundle unter 500 kB.
- [x] Anmelde- und Registrierungsseite bestehen die automatische Barrierefreiheitsprüfung in allen sechs Themes, Hell und Dunkel.
- [x] Bilder des Standbilds in Aurora, Abendrot und Beere (Hell, Dunkel, 320 px) angesehen.
- [x] README aktualisiert.
- [ ] Abnahme durch den User, danach Archivierung.
