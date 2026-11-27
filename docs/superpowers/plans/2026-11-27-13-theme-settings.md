# Einstellungsseite mit wählbaren Themes – Implementierungsplan (Stufe 13)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Eine Einstellungsseite, auf der man zwischen sechs Themes wählt; die Wahl wirkt sofort und liegt im Konto bzw. im Browser.

**Architecture:** `ColorTheme` ist ein Wert in der Domain neben der Darstellung (`Theme`) und läuft denselben Weg: Registrierung, Profil, `me`. Im Frontend verwaltet `PreferencesService` ihn und setzt `data-theme` am Wurzelelement. Jedes Theme besteht nur aus CSS-Variablen.

**Tech Stack:** unverändert; **keine neuen Pakete, keine Downloads, keine Webschriften.** Eine neue EF-Migration.

**Spec:** `UserStories/theme-settings.openspec.md` (nach der Abnahme am 2026-11-27: `UserStories/archive/2026-11-27-theme-settings.openspec.md`, Requirements in `UserStories/specs/user-profile.openspec.md`).

## Global Constraints
- Branch `feature/account-authentication`; nicht pushen, nicht mergen. Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`. Alle sichtbaren Texte DE und EN.
- Codes exakt: `aurora`, `slate`, `forest`, `sunset`, `berry`, `contrast`. Standard `aurora`. API-Feld `colorTheme`, `localStorage`-Schlüssel `colorTheme`, DOM-Attribut `data-theme`.
- `theme` bleibt die Darstellung (`system`, `light`, `dark`) mit `data-bs-theme`.
- Statusfarben (Erfolg, Warnung, Gefahr) ändern sich nicht. Text auf Verläufen ist weiß und erreicht auf jeder Stelle mindestens 4,5:1.
- Startbundle unter 500 kB.
- Das Volume `app-postgres-data` enthält jetzt ein echtes lokales Konto: **nicht löschen**; Tests und Proben nur mit `Persistence__UseVolume=false`. Vor Testläufen `aspire stop --non-interactive`.

---

### Task 1: Domain, Application und Abdeckungstest

**Files:** Create: `src/Domain/Accounts/ColorTheme.cs`, `Tests/Domain.Tests/ColorThemeTests.cs`; Modify: `src/Application/Abstractions/{IAccountDirectory,IProfileStore}.cs`, `Features/Profile/UpdatePreferences.cs`, `Features/Registration/{RegisterAccount,CompleteRegistration}.cs`, Tests in `Tests/Application.Tests` (`RegistrationTests`, `ProfileTests`, `Fakes`, `FakeSecondFactor`)

**Interfaces – Produces:**
```csharp
public enum ColorTheme { Aurora, Slate, Forest, Sunset, Berry, Contrast }

public static class ColorThemes
{
    /// <summary>Nur die festgelegten Codes in Kleinschreibung; Zahlen oder andere Schreibweisen nicht.</summary>
    public static bool TryParse(string? code, out ColorTheme theme);
    public static string Code(this ColorTheme theme);
}

record NewAccount(EmailAddress Email, string Password, Language Language, Theme Theme, ColorTheme ColorTheme);
record CompleteRegistration(EmailAddress Email, string Password, Language Language, Theme Theme, ColorTheme ColorTheme);
record RegisterAccount(string? Email, string? Password, string? Language, string? Theme, string? ColorTheme = null);
record UpdatePreferences(string AccountId, string? Language, string? Theme, string? ColorTheme);
record Profile(string Email, string? DisplayName, string Language, string Theme, IReadOnlyList<string> Roles, string ColorTheme);
Task IProfileStore.SetPreferencesAsync(string accountId, Language language, Theme theme, ColorTheme colorTheme);
```
`AccountMail`-Regel gilt weiter: Nachrichten überschreiben `ToString()`.

- [x] **Step 1: Rote Tests.** Domain: jeder Code wird erkannt und zurückgegeben; `"Aurora"`, `"1"`, `" slate "`, `""`, `null`, `"neon"` nicht. Application: Registrierung mit `sunset` reiht `ColorTheme.Sunset` ein; ohne oder mit unbekanntem Wert `Aurora`; `UpdatePreferences` mit unbekanntem oder fehlendem `ColorTheme` liefert `false` und ändert **nichts** (auch Sprache nicht).
- [x] **Step 2: Implementierung.** `TryParse` über eine feste Zuordnung (`Dictionary<string, ColorTheme>` mit `StringComparer.Ordinal`), kein `Enum.TryParse`.
- [x] **Step 3:** Domain- und Application-Tests grün (Build von Infrastructure und Api folgt in Task 2). Kein Commit.

### Task 2: Speichern, API und Reqnroll

**Files:** Modify: `src/Infrastructure/Identity/{ApplicationUser,AccountDirectory,ProfileStore,AppDbContext}.cs`, `src/Api/Endpoints/ProfileEndpoints.cs`, Migration `AddColorTheme`; Test: `Tests/Specs/Features/Themes.feature`, `Tests/Specs/Steps/ThemeSteps.cs`, `Tests/Domain.Tests/Repository/SpecCoverageTests.cs`, `Tests/spec-coverage.md`

- [x] **Step 1: Abdeckungstest erweitern.** Er liest alle `UserStories/*.openspec.md` (nur oberste Ebene, ohne `archive/` und `specs/`), Namen ohne Doppelte. Er wird dadurch **rot**, bis Task 5 alle Scenarios belegt; die Zwischen-Commits bis dahin entfallen.
- [x] **Step 2: Rote Reqnroll-Scenarios** in `Themes.feature`, gleichnamig zur Spec: „Gewähltes Theme folgt dem Konto“ (speichern, mit zweitem Client anmelden, `me` liefert `berry`), „Neues Konto übernimmt das aktive Theme“, „Konto ohne eigene Theme-Wahl“ (Registrierung ohne `colorTheme`, `me` liefert `aurora`), „Unbekanntes Theme“ (400 `preferences.invalid`, danach alter Wert).
- [x] **Step 3: Implementierung.** `ApplicationUser.ColorTheme` (`ColorTheme`, als `int`, Standard `Aurora`).
`ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add AddColorTheme --project src/Infrastructure --startup-project src/Api --output-dir Migrations`
Erwartet: genau ein `AddColumn<int>` mit `defaultValue: 0` (= Aurora, gilt für vorhandene Konten). Anderes → anhalten. `PreferencesRequest(string? Language, string? Theme, string? ColorTheme)`; `Profile` liefert `ColorTheme.Code()`.
- [x] **Step 4:** OpenAPI-Vertragstest unverändert in den Statuscodes; neue Reqnroll-Scenarios grün.

### Task 3: Frontend – Zustand und Einstellungsseite

**Files:** Create: `src/web/src/app/core/color-themes.ts`, `src/web/src/app/features/settings/settings.page.{ts,html}`, `Tests/web/settings.page.spec.ts`; Modify: `core/{preferences.service,account-preferences,session.service}.ts`, `public/theme-init.js`, `features/registration/{registration-api.service,register.page}.ts`, `app.routes.ts`, `app.html`, `features/profile/display-name.section.ts` bzw. `profile.preferencesHint`, `public/i18n/{de,en}.json`; Tests: `preferences.service.spec.ts`, `account-preferences.spec.ts`, `register.page.spec.ts`, `app.spec.ts`

**Interfaces – Produces:**
```ts
export const colorThemes = ['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast'] as const;
export type ColorTheme = (typeof colorThemes)[number];
export const isColorTheme = (value: unknown): value is ColorTheme => colorThemes.includes(value as ColorTheme);

PreferencesService.colorTheme: Signal<ColorTheme>;
PreferencesService.setColorTheme(theme: ColorTheme): void;   // localStorage + data-theme
AccountPreferences.setColorTheme(theme: ColorTheme): void;   // zusätzlich ins Konto
```

- [x] **Step 1: Rote Tests.**
  1. Service: Standard `aurora`; gespeicherter gültiger Wert gilt; ungültiger Wert → `aurora`; gesperrter Speicher wirft nicht; `setColorTheme` setzt `data-theme` und lässt `data-bs-theme` unverändert.
  2. Konto: Sitzung mit `colorTheme` hat Vorrang; fehlt oder ungültig → lokale Wahl bleibt; angemeldet sendet jede Änderung `language`, `theme`, `colorTheme`; abgemeldet keine Anfrage.
  3. Registrierung sendet `colorTheme`.
  4. Seite: sechs Optionsfelder `name="colorTheme"` und drei `name="appearance"` in je einem `fieldset` mit `legend`; die aktive Wahl ist `checked`; Auswahl ruft die Änderung ohne Neuladen auf; jede Vorschau trägt `data-theme` und `aria-hidden="true"`; Test „Einstellungsseite ohne Anmeldung“.
  5. Navigation: „Einstellungen“ erscheint immer (`app.spec` entsprechend anpassen); Route `settings` ohne Guard mit Titel `settings.title`.
- [x] **Step 2: Implementierung.** Optionsfelder sind echte `input type="radio"`; die Kachel ist ihr `label`. Pfeiltasten und Fokus kommen damit vom Browser. `theme-init.js`:
```js
const color = localStorage.getItem('colorTheme');
if (['aurora', 'slate', 'forest', 'sunset', 'berry', 'contrast'].includes(color))
  document.documentElement.setAttribute('data-theme', color);
```
(innerhalb des vorhandenen `try`).

| Schlüssel | DE | EN |
|---|---|---|
| `shell.settings` | Einstellungen | Settings |
| `settings.title` | Einstellungen | Settings |
| `settings.appearance` | Darstellung | Appearance |
| `settings.theme` | Theme | Theme |
| `settings.hint` | Angemeldet wird deine Wahl im Konto gespeichert, sonst in diesem Browser. | When signed in, your choice is saved to your account, otherwise in this browser. |
| `themes.<code>.name` | siehe Spec | siehe Spec |
| `themes.aurora.description` | Leuchtende Verläufe | Glowing gradients |
| `themes.slate.description` | Ruhig und sachlich | Calm and matter-of-fact |
| `themes.forest.description` | Gedecktes Grün | Muted green |
| `themes.sunset.description` | Warme Verläufe | Warm gradients |
| `themes.berry.description` | Violett mit runden Knöpfen | Violet with round buttons |
| `themes.contrast.description` | Schwarzweiß mit klaren Kanten | Black and white with sharp edges |

`profile.preferencesHint`: „Darstellung und Theme wählst du unter „Einstellungen“, die Sprache oben in der Kopfzeile.“ / “Choose appearance and theme under “Settings”, and the language in the header.” Zusammengesetzte Schlüssel (`themes.`) im Übersetzungs-Regeltest ergänzen.
- [x] **Step 3:** `npm run test:web` grün.

### Task 4: Die sechs Themes

**Files:** Create: `src/web/src/_themes.scss`, `Tests/Domain.Tests/Repository/ThemeStyleTests.cs`; Modify: `src/web/src/styles.scss`

**Variablen je Theme** (Block `[data-theme="<code>"]`, Aurora zusätzlich als `:root`):
`--primary-base`, `--primary-bg`, `--primary-contrast`, `--primary-fg`, `--primary-fg-emphasis`, `--primary-bg-subtle`, `--primary-bg-muted`, `--primary-border`, `--primary-focus-ring`; `--brand-from`, `--brand-to`, `--brand-gradient`, `--hero-gradient`; `--panel-radius`, `--control-radius`, `--panel-shadow`, `--page-decoration`.
Die heutigen `--aurora-*` heißen danach `--brand-*`.

| Code | Primärreihe | `--brand-from` → `--brand-to` | `--hero-gradient` (Stopps) | Rundung Karte / Knopf | Schmuck, Bewegung |
|---|---|---|---|---|---|
| aurora | blue | `#4338ca` → `#0e7490` | `#312e81, #1d4ed8, #0f766e` | 1rem / wie bisher | ja |
| slate | blue | `#1d4ed8` → `#1d4ed8` | `#1e293b, #334155` | .5rem / .375rem | nein |
| forest | green | `#166534` → `#166534` | `#14532d, #166534` | .625rem / .5rem | nein |
| sunset | orange | `#9a3412` → `#9f1239` | `#7c2d12, #9a3412, #9f1239` | 1rem / .625rem | ja |
| berry | purple | `#86198f` → `#6b21a8` | `#701a75, #6b21a8` | 1.25rem / 999px | ja, ohne Bewegung |
| contrast | gray | `#111111` → `#111111` | `#000000, #1f1f1f` | 0 / 0 | nein, keine Schatten |

Primärreihen über ein SCSS-Mixin aus den Bootstrap-Farbreihen (hell Stufe 600/700/800, dunkel 300/200; `bg-subtle` 100/900). `contrast` setzt die Werte ausdrücklich: Primär schwarz im Hellen und fast weiß im Dunkeln, `--primary-contrast` jeweils die Gegenfarbe; in Dunkel bekommen Symbolflächen einen hellen Rand.

- [x] **Step 1: Rote Regeltests** (`ThemeStyleTests`, lesen die Quelldateien):
  1. Für jeden Wert von `ColorTheme`: ein Block `[data-theme="<code>"]` in `_themes.scss`, `themes.<code>.name` und `.description` in beiden Sprachen, der Code in `theme-init.js` und in `color-themes.ts`.
  2. „Jedes Theme ist lesbar“ (Teil 1): Jede Hex-Farbe in `--brand-from`, `--brand-to` und `--hero-gradient` jedes Themes erreicht mit Weiß mindestens 4,5:1, auch alle 200 Zwischenschritte zwischen benachbarten Stopps und mit Helligkeit 0,9 (Zustand beim Darüberfahren). Gegenprobe: eine Farbe auf `#22d3ee` setzen → rot.
  3. Keine `url(http` und kein `@import` fremder Adressen in den Styles.
- [x] **Step 2: Implementierung.** `styles.scss` benutzt nur noch die Variablen; Schmuck und Bewegung hängen an `--page-decoration` bzw. an `:root[data-theme="aurora"]` und `"sunset"`. Aurora muss **unverändert aussehen**: vorher und nachher Bildvergleich der Anmeldung, des Profils und der Benutzerverwaltung (hell, dunkel), wie in Stufe 9.
- [x] **Step 3:** `npm run build:web` ohne Budget-Warnung; Regeltests grün.

### Task 5: Browsertests, Doku, Abschluss

**Files:** Create: `Tests/E2E/ThemeTests.cs`; Modify: `Tests/E2E/AccessibilityTests.cs` (gemeinsame Prüfmethode `internal`), `Tests/spec-coverage.md`, README, `.claude/skills/ux-agent/SKILL.md`, beide Specs (Verweis bzw. Status), dieser Plan

- [x] **Step 1: E2E** (je Test mit „Bewegung reduzieren“, damit die Matrix schnell bleibt):
  1. „Theme wählen“: wählen, `data-theme` und Farbe des Hauptknopfs ändern sich sofort und bleiben nach dem Neuladen.
  2. „Theme und Darstellung sind unabhängig“.
  3. „Theme per Tastatur wählen“: mit Tab zur Gruppe, Pfeiltaste, Wirkung.
  4. „Jedes Theme ist lesbar“ (Teil 2): axe für 6 Themes × Hell und Dunkel auf Anmeldung (mit Fehlermeldung), Einstellungen, Profil (mit Passkey) und Kontoliste; dazu Umbruch bei 320 px. Befunde sammeln und gemeinsam melden.
  5. Das vorhandene „Bewegung endet von selbst“ zusätzlich für `sunset`.
- [x] **Step 2:** Bilder aller sechs Themes (Einstellungsseite hell und dunkel, Profil je Theme) ansehen und dem User schicken.
- [x] **Step 3:** `dotnet test --solution App.slnx` dreimal, `npm run test:web && npm run build:web` grün. Der Abdeckungstest ist jetzt grün. **Commits:** `feat: add selectable colour themes` (Backend, Frontend, Tests, Spec-Status) und `docs: record stage 13 results`.
- [x] **Step 4:** Mit dem vorhandenen lokalen Volume `aspire start`: Migration läuft, das Konto `admin@example.test` besteht weiter, Rolle und Passkey unverändert (nur lesend prüfen). Danach die App wieder stoppen, falls sie vorher nicht lief.

## Was danach offen bleibt
- Die Original-Themes von Bootswatch gibt es erst, wenn es sie für Bootstrap 6 gibt oder die App auf Bootstrap 5 wechselt.
- Die automatische Kontrastprüfung deckt die geprüften Ansichten und Zustände ab, nicht jeden Fokus- oder Hover-Zustand.
- Prüfung auf echten Geräten, in Safari, Firefox und mit Screenreader bleibt manuell.

---

## Ergebnisse (2026-11-27)

Die Einstellungsseite und die sechs Themes sind umgesetzt (Commit `1d3de70`). Der Product Owner hat die Themes am 2026-11-27 abgenommen; die Spec ist archiviert.

**Prüfungen:** dreimal 473 von 473 .NET-Tests grün, 161 von 161 Angular-Tests, Build ohne Warnungen, Startbundle 446 kB, keine neuen Pakete. Aurora in 8 Ansichten (hell und dunkel) pixelgleich mit dem Stand davor. Gegenproben: eine zu helle Verlaufsfarbe → `ThemeStyleTests` rot; eine blasse Primärfarbe in Wald → Browser-Matrix rot, nur für Wald. Mit der vorhandenen lokalen Datenbank lief die Migration `AddColorTheme`; `admin@example.test` ist unverändert (bestätigt, 1 Passkey, Administrator, nicht gesperrt) und hat Aurora.

**Abweichungen:**
- Beim Ansehen der Bilder gefunden: Im dunklen Kontrast-Theme war die Linie unter der Kopfzeile Schwarz auf Schwarz, in der Vorschaukachel stand nur ein hohler Rahmen. axe meldet so etwas nicht. Neuer Browsertest (vorher rot), dann eigene Linienfarben im Block `contrast`; der Vorschaubalken nutzt jetzt dieselben Variablen wie die Kopfzeile.
- Kanten an Symbolflächen sind `outline` statt `border`, weil ein Rand Aurora um 1 px verschoben hätte.
- Aurora verwendet in Dunkel für Links die Stufe 400 (wie Bootstrap selbst), nicht 300.
- `E2E.csproj` referenziert zusätzlich die Domain, damit die Matrix alle Werte von `ColorTheme` durchläuft.
- Ein Reqnroll-Schritt wurde umbenannt, weil es den Wortlaut schon gab; `AccountSteps` sendet jetzt `colorTheme`.
- Die Primärfarben-Variablen heißen wie in Task 4; für Rundungen und Schatten sind weitere dazugekommen. `--panel-shadow` heißt `--auth-shadow`, `--hero-shadow` und `--button-shadow`.

**Nicht geprüft:** echte Geräte, Safari, Firefox, Screenreader.

