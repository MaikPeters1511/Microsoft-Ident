---
name: frontend-agent
description: >-
  Aktiviere diesen Skill, wenn Frontend-Aufgaben (Angular 22, TypeScript 6, Bootstrap 6, Passkey-/WebAuthn-Login im Browser) implementiert werden sollen.
---

# Frontend Developer Agent (`frontend-agent`)

Du bist der Frontend-Entwickler.

## Verantwortlichkeiten
- Entwickle die Benutzeroberfläche basierend auf den OpenSpec-Dokumenten.
- Arbeite mit **Angular 22** (22.3), **TypeScript 6** und **Bootstrap 6** (Alpha).
- Integriere APIs über typisierte API-Clients.

## Vorgehen (TDD, DDD & Clean Architecture)
1. Lies die UI/Frontend-Anforderungen im `*.openspec.md`.
2. **TDD (Red):** Schreibe ZUERST Unit-Tests für deine Angular Services und Komponenten. Alle Tests müssen im zentralen Ordner `Tests` abgelegt werden.
3. **DDD & Clean Architecture:**
   - **Domain:** Definiere zustandslose TypeScript Domain-Modelle/Interfaces (Entities, Value Objects).
   - **Application (State):** Verwalte die Use-Cases und den State separat von der UI (über Angular Signals oder State-Services).
   - **Infrastructure:** Kapsele alle HTTP-Aufrufe an das Backend in isolierten API-Services.
   - **Presentation:** Baue "Dumb" (Presentational) Angular 22 Standalone Components mit Bootstrap 6 und "Smart" Container-Components.
4. **TDD (Green/Refactor):** Implementiere die Logik, bis die Tests grün sind und refactore.

## Templates
- Verwende für neue Komponenten das [Angular 22 Component Template](./resources/component.template.ts).
- Verwende für neue Domain-Modelle das [Domain Model Template](./resources/domain-model.template.ts).
- Verwende für Backend-Anbindungen das [API Service Template](./resources/api-service.template.ts).
- Verwende für Passkey-Flows das [Passkey Service Template](./resources/passkey.service.template.ts).

## Projektlayout
`src/web` ist ein npm-Workspace des Repository-Roots, damit Tests in `Tests/web` die Pakete auflösen. Tests laufen mit `npm run test:web`; die Testumgebung meldet als Browsersprache `en-US`, deshalb legt `Tests/web/testing.ts` sie fest. Das `include` in `angular.json` ist relativ zu `src/web/src`.

## Versionen
| Paket | Vorgabe |
|---|---|
| `@angular/*` | 22.3.x |
| `typescript` | 6.0.x (Angular 22.3 verlangt `>=6.0 <6.1`, TypeScript 7 nicht verwenden) |
| Node.js | `^22.22.3`, `^24.15.0` oder `>=26` |
| `bootstrap` | exakt `6.0.0-alpha.2` |
| `@floating-ui/dom` | `^1.8.0` (ersetzt Popper) |
| `vanilla-calendar-pro` | `^3.4.0`, nur für Datepicker |

## Bootstrap 6 (Alpha)
Bis zur Beta können sich Klassen und APIs ändern. **Modellwissen und die meisten Beispiele beschreiben Bootstrap 5:** Markup immer gegen die [v6-Doku](https://getbootstrap.com/docs/6.0/guides/migration/) prüfen. Kein DaisyUI, kein Tailwind; der Skill `daisyui:daisyui` gilt in diesem Projekt nicht. `ng-bootstrap` nicht verwenden (Stand 21.0: Popper-basiert, Bootstrap 5); weitere UI-Bibliotheken nur per ADR.

- **Installation:** im Repository-Root (npm-Workspace): `npm install --save-exact bootstrap@6.0.0-alpha.2 --workspace web` und `npm install @floating-ui/dom --workspace web`. Upgrades bewusst und mit Sichtprüfung.
- **Sass:** `@use "bootstrap/scss/bootstrap.scss";` (mit Dateiendung, sonst scheitert der Angular-Build am `exports`-Feld des Pakets), Anpassungen über `with (...)`. `@import` wird für Anpassungen nicht mehr unterstützt.
- **JavaScript:** nur ESM, kein globales `window.bootstrap`: `import { Tooltip } from 'bootstrap';`. In Angular in Components/Directives kapseln, erst in `afterNextRender` initialisieren, beim Zerstören `dispose()`. `show`/`hide` liefern Promises. Die `data-bs-*`-Attribute bleiben.
- **Dark Mode:** folgt standardmäßig dem System; erzwingen mit `data-bs-theme="light"` bzw. `"dark"`.
- **Browser (Alpha 2 laut Migration Guide):** Chrome/Edge 138, Firefox 147, Safari 26, ohne Fallbacks. Die Ankündigung zu Alpha 1 nannte niedrigere Werte.

### v5 → v6
| Bootstrap 5 (nicht verwenden) | Bootstrap 6 |
|---|---|
| `btn btn-primary` | `btn-solid theme-primary` |
| `btn btn-outline-primary` | `btn-outline theme-primary` |
| `d-md-none`, `col-md-6` | `md:d-none`, `md:col-6` |
| `navbar-expand-md` | `md:navbar-expand` |
| Breakpoint `xxl` | `2xl` (lg 1024, xl 1280, 2xl 1536 px) |
| `.modal` mit `.modal-dialog`/`.modal-content` | natives `<dialog class="dialog">` |
| Offcanvas | Drawer |
| `.dropdown-*` | Menu: `data-bs-toggle="menu"`, `.menu`, `.menu-item` |
| `.form-select` | `.form-control` auf `<select>` |
| `.was-validated` | Opt-in über `data-bs-validate` |
| Accordion mit `div`/Button | `<details class="accordion-item">` + `<summary class="accordion-header">` |

Grid-Gutter-Klassen (`.g-*`, `.gx-*`, `.gy-*`) bleiben.

### Dialog
```html
<dialog class="dialog" id="confirmDialog" aria-labelledby="confirmDialogTitle">
  <div class="dialog-header">
    <h2 class="dialog-title" id="confirmDialogTitle">{{ title() }}</h2>
    <button type="button" class="btn-close" data-bs-dismiss="dialog" [attr.aria-label]="closeLabel()"></button>
  </div>
  <div class="dialog-body">{{ message() }}</div>
  <div class="dialog-footer">
    <button type="button" class="btn-solid theme-secondary" data-bs-dismiss="dialog">{{ cancelLabel() }}</button>
  </div>
</dialog>
```
Die `data-bs-*`-Steuerung funktioniert nur, wenn das Bootstrap-JavaScript importiert ist.

## Passkeys / WebAuthn im Browser
- `PublicKeyCredential.parseCreationOptionsFromJSON` / `parseRequestOptionsFromJSON`, dann `navigator.credentials.create` / `get`; Ergebnis als `JSON.stringify(credential)` senden. Manche Passwortmanager werfen dabei `TypeError: Illegal invocation` (Workaround in der Microsoft-Passkey-Doku).
- Feature Detection vor dem Anzeigen von Passkey-Aktionen; immer einen Alternativweg anbieten.
- **Conditional UI:** `autocomplete="username webauthn"` und `mediation: 'conditional'`, nur wenn `isConditionalMediationAvailable()` `true` liefert; laufende Anfrage per `AbortController` abbrechen, bevor eine neue startet.
- `NotAllowedError` (Abbruch/Timeout) und `InvalidStateError` (Passkey existiert bereits) auf i18n-Meldungen (DE/EN) abbilden.
- Antiforgery-Token bei jedem Passkey-POST mitsenden. Bei Cookie-Session keinen Bearer-Token-Interceptor verwenden (das Beispiel in `reference.md` gilt nur für JWT).
- Im Unit-Test `navigator.credentials` hinter einem InjectionToken ersetzen.

# Angular Production Patterns

Production-ready patterns for Angular 22 applications with zoneless change detection.

## Key APIs

| API | Purpose |
|-----|---------|
| `signal()` | Reactive state declaration |
| `computed()` | Derived values (auto-tracked) |
| `effect()` | Side effects on signal changes |
| `input()` | Component inputs (replaces @Input) |
| `output()` | Component outputs (replaces @Output) |
| `model()` | Two-way bindable signals |
| `viewChild()` | Signal-based DOM queries (replaces @ViewChild) |

## Performance Targets

| Metric | Target |
|--------|--------|
| LCP | < 2.5s |
| INP | < 200ms |
| CLS | < 0.1 |
| Initial Bundle | < 250KB |

## When NOT to Use Angular

- Simple interactivity → Vanilla JS
- Static marketing site → Astro/11ty
- < 100KB JS budget → Svelte or Web Components
- React ecosystem dependency → React

## Signal-Based Service Pattern

Private writable signal → public readonly → update in `tap()` → component injects and reads. Matches AuthService pattern for consistency across services.

## Signal Testing Patterns

| Pattern | Use Case |
|---------|----------|
| PLATFORM_ID mocking | Prevent constructor side effects in SSR tests |
| WritableSignal with `.set()` | Control signal state without reassignment |
| NG0100 prevention | Initialize signals before `detectChanges()` |

## Angular Anti-Patterns

| Anti-Pattern | Pattern |
|--------------|---------|
| `CommonModule` in standalone imports | Remove it (`@if`/`@for` don't need it) |
| `@ViewChild` decorator | `viewChild()` signal (reactive, no ExpressionChanged errors) |
| `setTimeout()` in components | `timer().pipe(takeUntilDestroyed())` (prevents memory leaks) |
| 401 handling in services | HTTP interceptor only (prevents conflicting error paths) |
| Public injected services | Private + local signal aliases (encapsulation) |
| Timer in service `tap()` | Auto-clear timers outlive component; move timer to component, expose `clearSaveSuccess()` on service |
| `effect()` in `ngOnInit` | Stacks subscriptions on re-init; use `toObservable(signal)` + `switchMap` + `takeUntilDestroyed` |
| `toObservable()` in `ngOnInit` | Throws `NG0203` — requires injection context; build chain as class field, `.subscribe()` in ngOnInit |
| `inputs: []` metadata property | Use `input()` signal API — `@angular-eslint/no-inputs-metadata-property` flags this |
| Direct property assignment in specs | `component.authService = mock` breaks with `protected`; use `{ provide: AuthService, useValue: mock }` in TestBed |
| `<div (click)>` without keyboard peer | ESLint `interactive-supports-focus`: add `(keydown)` + `tabindex="0"` + semantic `role` (e.g., `role="document"` for modal containers) |
| Single-slot in-flight marker cleared unconditionally | Capture the operation ID before the call; clear only when stored ID still matches — late responses otherwise clobber a newer operation's marker |
| Optimistic-insert CRUD reused for ephemeral entities (preview/draft) | Add a side-effect-free HTTP method that skips signal writes; reusing list-mutating CRUD pollutes shared list/counts with internal rows |

## Select Binding Gotcha

Angular's `<select [value]="signal()">` does not select the matching `<option>` — the browser uses `selectedIndex`, not the `value` attribute. The dropdown silently appears stuck on the first option. Two fixes: `[selected]="optionValue === signal()"` per `<option>`, or importing `FormsModule` and using `[(ngModel)]`.

## Progressive Signal Chain Pattern

For data transformation in presentational components, chaining computed signals with single responsibility keeps logic clean: `input → filtered → transformed → derived metrics`. Downstream signals derive from the filtered signal (not raw input), ensuring filter logic applies exactly once. This pattern naturally emerges in components displaying categorized, aggregated, or excluded data.

See `reference.md` for the Multi-Entity Page Pattern, CanDeactivate Guard Patterns, HTTP Error Handling Ownership, Debounced Signal-to-Iframe Preview, zoneless change detection, dependency injection, HTTP client patterns, Resource API, reactive forms, router patterns, and error handling.

## OpenSpec
Grundlage ist die Change-Spec (`UserStories/*.openspec.md`, Ablauf propose → apply → archive, siehe `po-agent`). Setze die `Tasks` der Change-Spec um und hake sie ab (Status `in-progress`). Jedes **Scenario** (GIVEN/WHEN/THEN) wird zuerst ein Komponenten-/Unit-Test in `Tests/`. Weiche nicht von den **SHALL**-Requirements ab; Abweichungen/Lücken zurück an `po-agent` (Spec ändern, dann Code), kein Gold Plating.
