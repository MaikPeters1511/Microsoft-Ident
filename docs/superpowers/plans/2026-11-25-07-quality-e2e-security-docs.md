# Barrierefreiheit, E2E, Security-Review und Dokumentation – Implementierungsplan (Stufe 7)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Die Tasks 11–13 der Spec abschließen: Oberfläche auf WCAG 2.2 AA bringen, die zentralen Abläufe in einem echten Browser testen, die Anwendung härten und prüfen, die API dokumentieren.

**Architecture:** E2E-Tests liegen in `Tests/E2E` (TUnit + Playwright, installiertes Chrome, virtueller Authenticator über das Chrome DevTools Protocol) und starten den echten Aspire-Stack. Eine Dateisperre sorgt dafür, dass `Specs` und `E2E` Port 4200 nacheinander belegen. Regeln über das Repository (Übersetzungen, Abdeckung der Scenarios) sind schnelle TUnit-Tests ohne laufende Anwendung. OpenAPI entsteht aus Endpoint-Metadaten; gemeinsame Antworten ergänzt ein Transformer.

**Tech Stack:** .NET 11, C# 15, TUnit, Microsoft.Playwright 1.65.1, Deque.AxeCore.Playwright 4.14.0, Microsoft.AspNetCore.OpenApi 11.0.0, Angular 22, Bootstrap 6 Alpha, Transloco.

**Spec:** `UserStories/account-authentication.openspec.md` (Requirement „Barrierefreie Oberfläche“, Tasks 11–13, Definition of Done).

## Global Constraints
- Branch `feature/account-authentication`; nie auf `main` committen, nicht pushen, nicht mergen. Conventional Commits, englisch, mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- Commit nur nach grünem Lauf (mit `&&`).
- Alle Tests in `Tests/`. Test vor Implementierung; jeden neuen Test zuerst rot sehen. Ist ein Regeltest sofort grün, einen Verstoß einbauen, Rot beobachten, wieder entfernen.
- **Downloads nur diese, alle von nuget.org:** `Microsoft.Playwright` 1.65.1 (228 MB, MIT), `Deque.AxeCore.Playwright` 4.14.0 (0,04 MB, MIT), `Deque.AxeCore.Commons` 4.14.0 (0,4 MB, MPL-2.0; Prüfregeln axe-core) und `System.IO.Abstractions` 17.0.24 (0,4 MB, MIT) sowie die kleinen Abhängigkeiten, die NuGet dafür verlangt und die nicht im Cache liegen (laut Paketangaben `Newtonsoft.Json`, `System.ComponentModel.Annotations`, `System.IO.FileSystem.AccessControl`, `Microsoft.Bcl.AsyncInterfaces`, `System.Text.Json` und deren Abhängigkeiten). Nach der Wiederherstellung die tatsächlich neu geladenen Pakete im Ergebnis auflisten und mit `dotnet list … --vulnerable` prüfen. **Kein Browser-Download** (`playwright install` nicht ausführen), solange das installierte Chrome funktioniert. Alles andere erst nachfragen.
- Alle sichtbaren Texte über i18n (DE und EN).
- Keine neuen Funktionen außerhalb der Spec (kein Gold Plating).
- Befehle: `dotnet build App.slnx`, `dotnet test --solution App.slnx`, `npm run test:web`, `npm run build:web`. Vor Testläufen die Anwendung beenden (`aspire stop`).
- Nur Testkonten auf `localhost`. Testpasswörter aus den Specs, nie ein echtes.

## Vorab geprüft (2026-11-25)
| Punkt | Ergebnis |
|---|---|
| Scenarios der Spec | 73; 9 davon ohne gleichnamiges Reqnroll-Scenario: 8 sind durch andere Tests abgedeckt, **„Registrierung und Anmeldung per Tastatur“ gar nicht** |
| Übersetzungen | 139 direkt verwendete Schlüssel vorhanden; DE/EN-Gleichheit ist getestet; einziger fester Text: Produktname „App“ |
| Fehlerfokus | Nur Registrierung und Anmeldung fokussieren das fehlerhafte Feld. Passwort ändern, Anzeigename, Passwort vergessen, Passkey umbenennen und leerer 2. Faktor nicht. **Der Code bei der 2FA-Einrichtung zeigt bei leerer Eingabe gar nichts** |
| Seitentitel | auf jeder Seite „App“ (WCAG 2.4.2) |
| Security-Header | die API setzt keine eigenen |
| OpenAPI | keine Metadaten, kein Dokument; Paket 11.0.0 liegt im lokalen Cache |
| Browser | Google Chrome 158 installiert; kein Playwright-Browser und kein Playwright-Paket im Cache |
| **Nicht** vorab geprüft | ob Playwright mit diesem Chrome, dem Dev-Zertifikat und dem virtuellen Authenticator funktioniert (braucht den Download) → Task 4, Step 3 mit Abbruchbedingung |

---

### Task 1: Fehler dem Feld zuordnen und ankündigen

**Files:**
- Create: `src/web/src/app/core/focus-invalid.directive.ts`, `Tests/web/form-focus.spec.ts`
- Modify: alle Formulare mit Pflichtfeldern; `features/profile/two-factor.section.{ts,html}`; `features/session/login.page.ts`, `features/registration/register.page.ts` (eigene Fokuslogik entfernen)

**Interfaces:** Produces: Direktive `form[appFocusInvalid]`.

- [x] **Step 1: Failing Test** – `form-focus.spec.ts`
```ts
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { DisplayNameSection } from '../../src/web/src/app/features/profile/display-name.section';
import { PasskeysSection } from '../../src/web/src/app/features/profile/passkeys.section';
import { PasswordSection } from '../../src/web/src/app/features/profile/password.section';
import { TwoFactorSection } from '../../src/web/src/app/features/profile/two-factor.section';
import { ForgotPasswordPage } from '../../src/web/src/app/features/recovery/forgot-password.page';
import { ResetPasswordPage } from '../../src/web/src/app/features/recovery/reset-password.page';
import { ConfirmEmailPage } from '../../src/web/src/app/features/registration/confirm-email.page';
import { RegisterPage } from '../../src/web/src/app/features/registration/register.page';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { SecondFactorComponent } from '../../src/web/src/app/features/session/second-factor.component';
import { expectPost, render, setup, submit, type } from './testing';

/** Der Fokus liegt auf einem fehlerhaften Feld, und dessen Beschreibung ist die Fehlermeldung. */
function expectFocusedError(element: HTMLElement) {
  const field = document.activeElement as HTMLElement;
  expect(field.getAttribute('aria-invalid')).toBe('true');
  const description = element.querySelector(`#${field.getAttribute('aria-describedby')}`);
  expect(description?.textContent?.trim()).toBeTruthy();
}

describe('Fehler werden dem Feld zugeordnet und angekündigt', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ accountId: 'id-1', token: 'tok-1' }) } },
    });
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  it.each<[string, Type<unknown>]>([
    ['Registrierung', RegisterPage],
    ['Anmeldung', LoginPage],
    ['Passwort vergessen', ForgotPasswordPage],
    ['Passwort zurücksetzen', ResetPasswordPage],
    ['Bestätigung', ConfirmEmailPage],
    ['zweiter Faktor', SecondFactorComponent],
    ['Passwort ändern', PasswordSection],
  ])('%s: leeres Absenden', async (_name, component) => {
    const { fixture, element } = await render(component);
    (document.activeElement as HTMLElement | null)?.blur();

    await submit(fixture);
    await fixture.whenStable();

    expectFocusedError(element);
  });

  it('Anzeigename: zu lang', async () => {
    const { fixture, element } = await render(DisplayNameSection);

    await type(fixture, '#displayName', 'a'.repeat(51));
    await submit(fixture);

    expectFocusedError(element);
  });

  const settle = async (fixture: ComponentFixture<unknown>) => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };

  it('2FA einrichten: leerer Code', async () => {
    const { fixture, element, http } = await render(TwoFactorSection);
    http.expectOne('/api/auth/two-factor').flush({ enabled: false, recoveryCodesLeft: 0 });
    await settle(fixture);
    element.querySelector<HTMLButtonElement>('[data-test="setup"]')!.click();
    await settle(fixture);
    expectPost(http, '/api/auth/two-factor/setup').flush({ sharedKey: 'ABC', uri: 'otpauth://totp/App:a?secret=ABC' });
    await settle(fixture);

    element.querySelector('[data-test="enable-form"]')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle(fixture);

    expectFocusedError(element);
    http.expectNone('/api/auth/antiforgery');
  });

  it('Passkey umbenennen: leerer Name', async () => {
    const { fixture, element, http } = await render(PasskeysSection);
    http.expectOne('/api/auth/passkeys').flush([{ id: 'id-1', name: 'Laptop', createdAt: '2026-11-25T10:00:00+00:00' }]);
    await settle(fixture);
    element.querySelector<HTMLButtonElement>('[aria-label="Laptop umbenennen"]')!.click();
    await settle(fixture);

    await type(fixture, '#passkeyName', '   ');
    await submit(fixture);

    expectFocusedError(element);
  });
});
```
- [x] **Step 2:** `npm run test:web` → die Fälle ohne Fokuslogik FAIL (Registrierung und Anmeldung sind bereits grün).
- [x] **Step 3: Direktive**
```ts
import { Directive, ElementRef, Injector, afterNextRender, inject } from '@angular/core';

/** Nach dem Absenden zum ersten fehlerhaften Feld: Screenreader lesen dann Beschriftung und Fehlermeldung. */
@Directive({ selector: 'form[appFocusInvalid]', host: { '(submit)': 'focusFirstInvalid()' } })
export class FocusInvalidDirective {
  private readonly form = inject<ElementRef<HTMLFormElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected focusFirstInvalid(): void {
    // Erst nach dem Rendern stehen aria-invalid und die Meldung im DOM.
    afterNextRender(
      () => this.form.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(),
      { injector: this.injector },
    );
  }
}
```
Jedem `<form …>` mit validierten Feldern das Attribut `appFocusInvalid` geben und `FocusInvalidDirective` in `imports` der Komponente aufnehmen (Registrierung, beide Formulare der Bestätigung, Anmeldung, zweiter Faktor, Passwort vergessen/zurücksetzen/ändern, Anzeigename, Passkey umbenennen, 2FA aktivieren). In `login.page.ts` und `register.page.ts` den Fokusblock in `submit()` (`const first = …; first?.nativeElement.focus();`) samt dann ungenutzter `viewChild`-Referenzen entfernen.

In `two-factor.section.ts`: `protected readonly codeSubmitted = signal(false);`; in `beginSetup`-Erfolg `this.codeSubmitted.set(false);`; `enable()` beginnt mit `this.codeSubmitted.set(true);`. In der Vorlage:
```html
        <input id="setupCode" type="text" class="form-control" formControlName="code" autocomplete="one-time-code"
          inputmode="numeric" [attr.aria-invalid]="codeSubmitted() && form.controls.code.invalid"
          [attr.aria-describedby]="codeSubmitted() && form.controls.code.invalid ? 'setupCode-error' : null" />
        @if (codeSubmitted() && form.controls.code.invalid) {
          <p id="setupCode-error" class="fg-danger">{{ t('secondFactor.required') }}</p>
        }
```
- [x] **Step 4:** `npm run test:web && npm run build:web` → grün.
- [x] **Step 5:** `git add src/web Tests/web && git commit -m "fix(web): move focus to the invalid field in every form"`

---

### Task 2: Seitentitel und Fokus nach Seitenwechsel

**Files:** Create: `src/web/src/app/core/translated-title.strategy.ts`, `Tests/web/page-title.spec.ts`. Modify: `app.routes.ts`, `app.config.ts`, `app.ts`, `Tests/web/app.spec.ts`

- [x] **Step 1: Failing Tests** – `page-title.spec.ts`
```ts
import { TestBed } from '@angular/core/testing';
import { Router, TitleStrategy, provideRouter } from '@angular/router';
import { routes } from '../../src/web/src/app/app.routes';
import { PreferencesService } from '../../src/web/src/app/core/preferences.service';
import { TranslatedTitleStrategy } from '../../src/web/src/app/core/translated-title.strategy';
import { setup } from './testing';

describe('Seitentitel', () => {
  beforeEach(() => {
    setup();
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), { provide: TitleStrategy, useExisting: TranslatedTitleStrategy }],
    });
  });
  afterEach(() => vi.restoreAllMocks());

  it('benennt die Seite in der aktiven Sprache', async () => {
    await TestBed.inject(Router).navigateByUrl('/forgot-password');
    expect(document.title).toBe('Passwort vergessen – App');

    TestBed.inject(PreferencesService).setLanguage('en');
    expect(document.title).toBe('Forgot password – App');
  });

  it('hat für jede Route einen eigenen Titel', () => {
    const titles = routes.map((route) => route.title);
    expect(titles.every((title) => typeof title === 'string')).toBe(true);
    expect(new Set(titles).size).toBe(routes.length);
  });
});
```
Den erwarteten englischen Text vor dem Ausführen mit `en.json` (`forgot.title`) abgleichen; weicht er ab, gilt `en.json`.

In `app.spec.ts`:
```ts
  it('setzt den Fokus auf den Hauptbereich, wenn er beim Seitenwechsel verloren ginge', async () => {
    const fixture = TestBed.createComponent(App);
    document.body.appendChild(fixture.nativeElement);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/');
    await fixture.whenStable();
    (document.activeElement as HTMLElement | null)?.blur();

    await router.navigateByUrl('/?weiter');
    await fixture.whenStable();

    expect(document.activeElement?.id).toBe('main');
    document.body.replaceChildren();
  });
```
(`Router` aus `@angular/router` importieren; dafür in `provideRouter([])` die Route `{ path: '', children: [] }` ergänzen.)
- [x] **Step 2:** `npm run test:web` → FAIL.
- [x] **Step 3: Implementierung** – `translated-title.strategy.ts`
```ts
import { Injectable, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { BehaviorSubject, of, switchMap } from 'rxjs';

/** Routen tragen Übersetzungsschlüssel als Titel; der Titel folgt auch einem Sprachwechsel. */
@Injectable({ providedIn: 'root' })
export class TranslatedTitleStrategy extends TitleStrategy {
  private readonly key = new BehaviorSubject<string | null>(null);

  constructor() {
    super();
    const title = inject(Title);
    const transloco = inject(TranslocoService);
    this.key
      .pipe(
        switchMap((key) => (key ? transloco.selectTranslate<string>(key) : of(null))),
        takeUntilDestroyed(),
      )
      .subscribe((text) => title.setTitle(text ? `${text} – App` : 'App'));
  }

  override updateTitle(snapshot: RouterStateSnapshot): void {
    this.key.next(this.buildTitle(snapshot) ?? null);
  }
}
```
`app.routes.ts`: je Route `title`: `forgot-password` → `'forgot.title'`, `reset-password` → `'reset.title'`, `login` → `'login.title'`, `profile` → `'profile.title'`, `admin/users` → `'admin.title'`, `admin/users/:id` → `'admin.detailTitle'`, `register` → `'register.title'`, `confirm-email` → `'confirm.title'`.
`app.config.ts`: `{ provide: TitleStrategy, useExisting: TranslatedTitleStrategy }` in `providers`.
`app.ts`, im Konstruktor (Importe: `DOCUMENT`, `Injector`, `afterNextRender`, `NavigationEnd`, `takeUntilDestroyed`, `filter`, `skip`):
```ts
    const document = inject(DOCUMENT);
    const injector = inject(Injector);
    // Nach einem Seitenwechsel nur eingreifen, wenn der Fokus sonst am Seitenanfang landete.
    this.router.events
      .pipe(filter((event) => event instanceof NavigationEnd), skip(1), takeUntilDestroyed())
      .subscribe(() => afterNextRender(() => {
        if (document.activeElement === document.body) document.getElementById('main')?.focus();
      }, { injector }));
```
`router` muss dafür vor dem Konstruktor als Feld initialisiert sein (ist der Fall).
- [x] **Step 4:** `npm run test:web && npm run build:web` → grün.
- [x] **Step 5:** `git add src/web Tests/web && git commit -m "feat(web): add translated page titles and keep focus on navigation"`

---

### Task 3: Regeltests für Übersetzungen

**Files:** Create: `Tests/Domain.Tests/Repository/{RepositoryFiles,TranslationTests}.cs`

- [x] **Step 1: Tests**

`RepositoryFiles.cs`
```csharp
namespace App.Domain.Tests.Repository;

/// <summary>Zugriff auf Dateien des Repositorys für Regeltests.</summary>
internal static class RepositoryFiles
{
    public static string Root { get; } = FindRoot();

    public static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "App.slnx"))) return directory.FullName;
        throw new InvalidOperationException("App.slnx nicht gefunden.");
    }
}
```
`TranslationTests.cs`
```csharp
using System.Text.Json;
using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

public partial class TranslationTests
{
    private static readonly string WebApp = Path.Combine(RepositoryFiles.Root, "src/web/src/app");

    private static IEnumerable<string> Sources() => Directory.EnumerateFiles(WebApp, "*.*", SearchOption.AllDirectories)
        .Where(f => f.EndsWith(".ts", StringComparison.Ordinal) || f.EndsWith(".html", StringComparison.Ordinal));

    private static HashSet<string> Keys(string language)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        void Walk(JsonElement element, string prefix)
        {
            foreach (var property in element.EnumerateObject())
                if (property.Value.ValueKind == JsonValueKind.Object) Walk(property.Value, $"{prefix}{property.Name}.");
                else result.Add(prefix + property.Name);
        }
        using var document = JsonDocument.Parse(RepositoryFiles.Read($"src/web/public/i18n/{language}.json"));
        Walk(document.RootElement, "");
        return result;
    }

    [Test]
    [Arguments("de")]
    [Arguments("en")]
    public async Task EveryUsedKey_IsTranslated(string language)
    {
        var used = Sources().SelectMany(file =>
        {
            var text = File.ReadAllText(file);
            return DirectKey().Matches(text).Concat(ListedKey().Matches(text)).Select(m => m.Groups[1].Value);
        }).ToHashSet();

        await Assert.That(used.Count).IsGreaterThan(100);
        await Assert.That(string.Join(", ", used.Except(Keys(language)).Order())).IsEqualTo("");
    }

    // Zusammengesetzte Schlüssel findet die Suche nicht; ihre möglichen Werte stehen hier.
    [Test]
    [Arguments("de")]
    [Arguments("en")]
    public async Task EveryComposedKey_IsTranslated(string language)
    {
        string[] actions = ["grant", "revoke", "block", "unblock", "resetTwoFactor", "resend"];
        string[] confirmed = ["grant", "revoke", "block", "resetTwoFactor"];
        var expected = new[] { "roles.User", "roles.Administrator" }
            .Concat(actions.Select(a => $"admin.actions.{a}"))
            .Concat(confirmed.Select(a => $"admin.warnings.{a}"));
        var prefixes = Sources().SelectMany(f => ComposedKey().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value).Distinct().Order();

        await Assert.That(string.Join(", ", expected.Except(Keys(language)))).IsEqualTo("");
        // Ein neuer zusammengesetzter Schlüssel muss oben ergänzt werden.
        await Assert.That(string.Join(", ", prefixes)).IsEqualTo("admin.actions., admin.warnings., roles.");
    }

    [Test]
    public async Task Templates_ContainNoHardcodedText()
    {
        var findings = new List<string>();
        foreach (var file in Sources())
        {
            var source = File.ReadAllText(file);
            var template = file.EndsWith(".html", StringComparison.Ordinal)
                ? source
                : string.Join("\n", InlineTemplate().Matches(source).Select(m => m.Groups[1].Value));
            findings.AddRange(StaticLabel().Matches(template).Select(m => $"{Path.GetFileName(file)}: {m.Value}"));
            var text = Markup().Replace(template, "\n");
            findings.AddRange(text.Split('\n').Select(l => l.Trim())
                .Where(l => Word().IsMatch(l) && l != "App") // Produktname
                .Select(l => $"{Path.GetFileName(file)}: {l}"));
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [GeneratedRegex(@"\bt\('([A-Za-z0-9_.]+)'(?!\s*\+)")]
    private static partial Regex DirectKey();

    [GeneratedRegex(@"'((?:errors|passkeys|admin\.errors|secondFactor)\.[A-Za-z0-9_.]*[A-Za-z0-9_])'")]
    private static partial Regex ListedKey();

    [GeneratedRegex(@"t\('([A-Za-z0-9_.]+\.)'\s*\+")]
    private static partial Regex ComposedKey();

    [GeneratedRegex(@"template:\s*`(.*?)`", RegexOptions.Singleline)]
    private static partial Regex InlineTemplate();

    [GeneratedRegex("""(?<![\[\w.-])(?:aria-label|title|placeholder|alt)="[^"]*\p{L}{2}[^"]*" """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex StaticLabel();

    // Kommentare, Interpolationen, Tags (auch mit ">" in Attributwerten) und Kontrollblöcke.
    [GeneratedRegex("""<!--.*?-->|\{\{.*?\}\}|<[^<>"]*(?:"[^"]*"[^<>"]*)*>|@[a-z]+(?:\s[^\n{}]*)?\{|[{}]""", RegexOptions.Singleline)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\p{L}{2}")]
    private static partial Regex Word();
}
```
- [x] **Step 2:** `dotnet test --project Tests/Domain.Tests`. Meldet der Texttest Treffer, jeden prüfen: echter fester Text → übersetzen; Artefakt des Ausdrucks → Ausdruck korrigieren, **nicht** die Ausnahmeliste erweitern.
- [x] **Step 3: Gegentests** (jeweils Rot beobachten, wieder entfernen): `<p>Fester Text</p>` in eine Vorlage; `aria-label="Menü"` statisch; `t('gibt.es.nicht')`.
- [x] **Step 4:** `git add Tests/Domain.Tests && git commit -m "test: enforce complete translations and no hardcoded text"`

---

### Task 4: E2E-Grundlage

**Files:** Create: `Tests/Specs/Support/ExclusiveAppHost.cs`, `Tests/E2E/{E2E.csproj,AppUnderTest.cs,Browsers.cs,SmokeTests.cs}`. Modify: `Tests/Specs/Support/AppUnderTest.cs`, `Directory.Packages.props`, `App.slnx`

**Interfaces:** Produces: `Browsers.NewPageAsync(...) → UiSession(Page)`, `UiSession.AddAuthenticatorAsync()`.

- [x] **Step 1: Gemeinsamer Start mit Sperre** – `ExclusiveAppHost.cs`
```csharp
using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace App.Specs.Support;

/// <summary>
/// Das Frontend belegt den festen Port 4200. Testprojekte laufen als eigene Prozesse nebeneinander,
/// deshalb sichert eine Dateisperre den Port über Prozessgrenzen hinweg.
/// </summary>
public sealed class ExclusiveAppHost : IAsyncDisposable
{
    private readonly FileStream _lock;

    private ExclusiveAppHost(DistributedApplication app, FileStream portLock) => (Application, _lock) = (app, portLock);

    public DistributedApplication Application { get; }

    public static async Task<ExclusiveAppHost> StartAsync(string initialAdmin)
    {
        var portLock = await AcquireAsync(TimeSpan.FromMinutes(10));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var builder = await DistributedApplicationTestingBuilder.CreateAsync(
                typeof(App.AppHost.AppHostMarker),
                // Das Rate Limit selbst prüft Api.Tests mit eigener Einstellung.
                ["--Persistence:UseVolume=false", "--RateLimit:PermitLimit=10000",
                    "--Auth:SecurityStampInterval=00:00:02", $"--Admin:InitialEmail={initialAdmin}"],
                timeout.Token);
            var app = await builder.BuildAsync(timeout.Token);
            await app.StartAsync(timeout.Token);
            foreach (var resource in new[] { "api", "web", "mailpit" })
                await app.ResourceNotifications.WaitForResourceHealthyAsync(resource, timeout.Token);
            return new(app, portLock);
        }
        catch
        {
            await portLock.DisposeAsync();
            throw;
        }
    }

    private static async Task<FileStream> AcquireAsync(TimeSpan patience)
    {
        var path = Path.Combine(Path.GetTempPath(), "app-tests-port-4200.lock");
        var deadline = DateTime.UtcNow + patience;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(500);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Application.DisposeAsync();
        await _lock.DisposeAsync();
    }
}
```
`Tests/Specs/Support/AppUnderTest.cs` ersetzen:
```csharp
using Aspire.Hosting;
using Reqnroll;

namespace App.Specs.Support;

/// <summary>Genau ein AppHost je Testlauf. Er startet erst beim ersten Zugriff.</summary>
[Binding]
public static class AppUnderTest
{
    private static readonly Lazy<Task<ExclusiveAppHost>> Instance =
        new(() => ExclusiveAppHost.StartAsync(AdminFixture.InitialAddress));

    public static async Task<DistributedApplication> GetAsync() => (await Instance.Value).Application;

    [AfterTestRun]
    public static async Task StopAsync()
    {
        if (Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully)
            await (await Instance.Value).DisposeAsync();
    }
}
```
`dotnet test --project Tests/Specs` → weiterhin grün. **Commit** `test: guard the fixed test port across processes`

- [x] **Step 2: Projekt** – in `Directory.Packages.props`:
```xml
    <PackageVersion Include="Microsoft.Playwright" Version="1.65.1" />
    <PackageVersion Include="Deque.AxeCore.Playwright" Version="4.14.0" />
```
`E2E.csproj`
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="TUnit" />
    <PackageReference Include="Microsoft.Playwright" />
    <PackageReference Include="Deque.AxeCore.Playwright" />
    <PackageReference Include="Aspire.Hosting.Testing" />
    <ProjectReference Include="../../src/AppHost/AppHost.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Compile Include="../Specs/Support/ExclusiveAppHost.cs" Link="Shared/ExclusiveAppHost.cs" />
    <Compile Include="../Specs/Support/ApiClient.cs" Link="Shared/ApiClient.cs" />
    <Compile Include="../Specs/Support/Mailbox.cs" Link="Shared/Mailbox.cs" />
    <Compile Include="../Specs/Support/AccountFixture.cs" Link="Shared/AccountFixture.cs" />
    <Compile Include="../Specs/Support/Totp.cs" Link="Shared/Totp.cs" />
  </ItemGroup>
</Project>
```
In `App.slnx` unter `/Tests/`: `<Project Path="Tests/E2E/E2E.csproj" />`.

`AppUnderTest.cs`
```csharp
using Aspire.Hosting;

namespace App.Specs.Support;

/// <summary>Gleicher Name wie in Specs, damit die geteilten Helfer ihn finden.</summary>
public static class AppUnderTest
{
    public const string InitialAdmin = "e2e-admin@example.test";

    private static readonly Lazy<Task<ExclusiveAppHost>> Instance =
        new(() => ExclusiveAppHost.StartAsync(InitialAdmin));

    public static async Task<DistributedApplication> GetAsync() => (await Instance.Value).Application;

    [After(TestSession)]
    public static async Task StopAsync()
    {
        await App.E2E.Browsers.CloseAsync();
        if (Instance.IsValueCreated && Instance.Value.IsCompletedSuccessfully)
            await (await Instance.Value).DisposeAsync();
    }
}
```
`Browsers.cs`
```csharp
using System.Text.Json;
using App.Specs.Support;
using Microsoft.Playwright;

namespace App.E2E;

/// <summary>Eigener Kontext je Test: eigene Cookies und Einstellungen, nie das Profil der Person am Rechner.</summary>
public sealed class UiSession(IBrowserContext context, IPage page) : IAsyncDisposable
{
    private ICDPSession? _devtools;
    private string? _authenticatorId;

    public IPage Page => page;
    public IBrowserContext Context => context;

    /// <summary>Virtueller Authenticator mit Benutzerverifikation (nur Chromium).</summary>
    public async Task AddAuthenticatorAsync()
    {
        _devtools = await context.NewCDPSessionAsync(page);
        await _devtools.SendAsync("WebAuthn.enable");
        var result = await _devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true,
                ["hasUserVerification"] = true, ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
        _authenticatorId = result!.Value.GetProperty("authenticatorId").GetString();
    }

    /// <summary>Ohne Conditional UI meldet sich nur an, wer den Button betätigt.</summary>
    public Task DisableConditionalUiAsync() => context.AddInitScriptAsync(
        "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");

    public async ValueTask DisposeAsync() => await context.CloseAsync();
}

public static class Browsers
{
    private static readonly Lazy<Task<(IPlaywright Playwright, IBrowser Browser)>> Instance = new(LaunchAsync);

    private static async Task<(IPlaywright, IBrowser)> LaunchAsync()
    {
        var playwright = await Playwright.CreateAsync();
        // Standard ist das installierte Chrome; so muss kein Browser heruntergeladen werden.
        var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = Environment.GetEnvironmentVariable("E2E_BROWSER_CHANNEL") ?? "chrome",
        });
        return (playwright, browser);
    }

    public static async Task<UiSession> NewSessionAsync(
        ColorScheme scheme = ColorScheme.Light, int width = 1280, string? storageState = null)
    {
        await AppUnderTest.GetAsync();
        var context = await (await Instance.Value).Browser.NewContextAsync(new()
        {
            BaseURL = "https://localhost:4200", Locale = "de-DE", ColorScheme = scheme,
            ViewportSize = new() { Width = width, Height = 800 }, StorageState = storageState,
        });
        return new(context, await context.NewPageAsync());
    }

    public static async Task CloseAsync()
    {
        if (!Instance.IsValueCreated || !Instance.Value.IsCompletedSuccessfully) return;
        var (playwright, browser) = await Instance.Value;
        await browser.CloseAsync();
        playwright.Dispose();
    }
}
```
Zertifikatsfehler werden **nicht** ignoriert (kein `IgnoreHTTPSErrors`): Chrome bietet WebAuthn auf Seiten mit Zertifikatsfehler nicht an, und das Entwicklungszertifikat ist laut README vertrauenswürdig.

- [x] **Step 3: Machbarkeitsprobe** – `SmokeTests.cs`
```csharp
using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class SmokeTests
{
    [Test]
    public async Task VirtualAuthenticator_CreatesAndUsesAPasskey()
    {
        using var api = new ApiClient();
        var address = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(api, address);
        await using var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;

        await page.GotoAsync("/login");
        await page.GetByLabel("E-Mail-Adresse").FillAsync(address);
        await page.GetByLabel("Passwort", new() { Exact = true }).FillAsync(AccountFixture.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Anmelden", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Passkey hinzufügen" }).ClickAsync();
        await Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Abmelden" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Mit Passkey anmelden" }).ClickAsync();

        await Expect(page).ToHaveURLAsync(new Regex("/profile$"));
    }
}
```
`dotnet test --project Tests/E2E`. **Abbruchbedingung:** Scheitert der Start von Chrome, das Zertifikat oder der virtuelle Authenticator aus Gründen, die sich nicht in den Testdateien beheben lassen, **anhalten und fragen** (Alternative wäre `playwright install chromium`, ein zusätzlicher Download).
- [x] **Step 4:** `dotnet test --solution App.slnx` → alle Projekte grün, `Specs` und `E2E` nacheinander. **Commit** `test(e2e): add browser tests with a virtual authenticator`

---

### Task 5: Abläufe im Browser

**Files:** Create: `Tests/E2E/{Ui.cs,AccountFlowTests.cs,PasskeyFlowTests.cs,TwoFactorFlowTests.cs,AdminFlowTests.cs,KeyboardTests.cs,PreferenceTests.cs}`

Die Tests beschreiben vorhandenes Verhalten und dürfen sofort grün sein. Je Datei mindestens einen Gegentest (eine Erwartung oder das Verhalten absichtlich brechen, Rot beobachten, zurücknehmen). Schlägt ein Test fehl, zuerst die Ursache klären (Skill `superpowers:systematic-debugging`); ein echter Fehler der Anwendung wird mit eigenem Commit `fix:` behoben und im Ergebnis genannt.

- [x] **Step 1: Helfer** – `Ui.cs`
```csharp
using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

/// <summary>Bedienung über sichtbare Namen, so wie Menschen und Hilfstechnik die Seite wahrnehmen.</summary>
public static partial class Ui
{
    public static ILocator Button(this IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    public static ILocator Field(this IPage page, string label) => page.GetByLabel(label, new() { Exact = true });

    public static async Task FillSignInAsync(this IPage page, string address)
    {
        await page.Field("E-Mail-Adresse").FillAsync(address);
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Anmelden").ClickAsync();
    }

    public static async Task SignInAsync(this IPage page, string address)
    {
        await page.GotoAsync("/login");
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
    }

    public static async Task SignOutAsync(this IPage page)
    {
        await page.Button("Abmelden").ClickAsync();
        await page.ExpectPathAsync("/login");
    }

    public static Task ExpectPathAsync(this IPage page, string path) =>
        Expect(page).ToHaveURLAsync(new Regex($"{Regex.Escape(path)}(\\?.*)?$"));

    public static async Task<string> NewConfirmedAccountAsync()
    {
        using var api = new ApiClient();
        var address = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(api, address);
        return address;
    }

    public static ILocator TwoFactorSection(this IPage page) =>
        page.Locator("section[aria-labelledby=two-factor-heading]");

    /// <summary>Richtet 2FA über die Oberfläche ein; liefert Schlüssel und einen Wiederherstellungscode.</summary>
    public static async Task<(string Key, string RecoveryCode)> EnableTwoFactorAsync(this IPage page)
    {
        await page.Button("2FA einrichten").ClickAsync();
        var key = (await page.TwoFactorSection().Locator("p code").InnerTextAsync()).Trim();
        await page.Field("App-Code").FillAsync(Totp.Code(key));
        await page.Button("Aktivieren").ClickAsync();
        var first = page.TwoFactorSection().Locator("li code").First;
        var recovery = (await first.InnerTextAsync()).Trim();
        await page.Button("Ich habe die Codes gespeichert").ClickAsync();
        return (key, recovery);
    }
}
```
- [x] **Step 2: Konto** – `AccountFlowTests.cs`
```csharp
using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AccountFlowTests
{
    [Test]
    public async Task RegisterConfirmSignIn_AndReturnToTheRequestedPage()
    {
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        var address = AccountFixture.NewAddress();

        await page.GotoAsync("/register");
        await page.Field("E-Mail-Adresse").FillAsync(address);
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Registrieren").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Fast geschafft" })).ToBeVisibleAsync();

        var (accountId, token) = await AccountFixture.LinkAsync(address, AccountFixture.ConfirmationSubject, "confirm-email");
        await page.GotoAsync($"/confirm-email?accountId={Uri.EscapeDataString(accountId)}&token={Uri.EscapeDataString(token)}");
        // Das Token darf nicht in Adresszeile und Verlauf bleiben.
        await Expect(page).ToHaveURLAsync(new Regex("/confirm-email$"));
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Konto bestätigen").ClickAsync();
        await Expect(page.GetByText("Dein Konto ist bestätigt.")).ToBeVisibleAsync();

        await page.GotoAsync("/profile");
        await page.ExpectPathAsync("/login");
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
        await Expect(page.GetByText(address)).ToBeVisibleAsync();

        await page.SignOutAsync();
        await page.GotoAsync("/profile");
        await page.ExpectPathAsync("/login");
    }
}
```
- [x] **Step 3: Passkeys** – `PasskeyFlowTests.cs`; `SmokeTests.cs` bleibt als Test für den Button-Weg.
```csharp
namespace App.E2E;

public class PasskeyFlowTests
{
    [Test]
    public async Task ConditionalUi_SignsInWithoutTypingAnAddress()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;
        await page.SignInAsync(address);
        await page.Button("Passkey hinzufügen").ClickAsync();
        await Microsoft.Playwright.Assertions.Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();

        // Nach dem Abmelden startet die Anmeldeseite die Conditional UI von selbst.
        await page.Button("Abmelden").ClickAsync();

        await page.ExpectPathAsync("/profile");
    }
}
```
Wählt der virtuelle Authenticator bei der Conditional UI nichts aus (Verhalten von Chrome, nicht vorab geprüft), diesen Test entfernen und das im Ergebnis festhalten; die Conditional UI bleibt dann durch die Angular-Tests abgedeckt.

- [x] **Step 4: 2FA** – `TwoFactorFlowTests.cs`
```csharp
using static Microsoft.Playwright.Assertions;
using App.Specs.Support;

namespace App.E2E;

public class TwoFactorFlowTests
{
    [Test]
    public async Task EnableTwoFactor_ThenSignInWithAppCodeAndRecoveryCode()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        await page.SignInAsync(address);
        var (key, recovery) = await page.EnableTwoFactorAsync();
        await Expect(page.GetByText("2FA ist aktiv.")).ToBeVisibleAsync();
        await page.SignOutAsync();

        await page.FillSignInAsync(address);
        // Der Code aus der Einrichtung gilt nicht noch einmal; der nächste Zeitschritt wird akzeptiert.
        await page.Field("App-Code").FillAsync(Totp.Code(key, 1));
        await page.Button("Bestätigen").ClickAsync();
        await page.ExpectPathAsync("/profile");
        await page.SignOutAsync();

        await page.FillSignInAsync(address);
        await page.Button("Wiederherstellungscode verwenden").ClickAsync();
        await page.Field("Wiederherstellungscode").FillAsync(recovery);
        await page.Button("Bestätigen").ClickAsync();
        await page.ExpectPathAsync("/profile");
    }
}
```
- [x] **Step 5: Administration** – `AdminFlowTests.cs`
```csharp
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

/// <summary>Meldet den ersten Administrator einmal stark an; Tests übernehmen seine Cookies.</summary>
public static class StrongAdmin
{
    private static readonly Lazy<Task<string>> State = new(CreateAsync);

    public static async Task<UiSession> NewSessionAsync(ColorScheme scheme = ColorScheme.Light, int width = 1280) =>
        await Browsers.NewSessionAsync(scheme, width, await State.Value);

    private static async Task<string> CreateAsync()
    {
        using var api = new ApiClient();
        await AccountFixture.CreateConfirmedAsync(api, AppUnderTest.InitialAdmin);
        await using var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;
        await page.SignInAsync(AppUnderTest.InitialAdmin);

        await page.GetByRole(AriaRole.Link, new() { Name = "Administration" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("starke Anmeldung");

        await page.GotoAsync("/profile");
        await page.Button("Passkey hinzufügen").ClickAsync();
        await Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();
        await page.SignOutAsync();
        await page.Button("Mit Passkey anmelden").ClickAsync();
        await page.ExpectPathAsync("/profile");
        return await session.Context.StorageStateAsync();
    }
}

public class AdminFlowTests
{
    [Test]
    public async Task SearchBlockAndUnblockAnAccount()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var admin = await StrongAdmin.NewSessionAsync();
        await using var visitor = await Browsers.NewSessionAsync();
        var page = admin.Page;

        await page.GotoAsync("/admin/users");
        await page.Field("Suche nach E-Mail oder Anzeigename").FillAsync(address);
        await page.Button("Suchen").ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
        await page.Button("Konto sperren").ClickAsync();
        await page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Konto sperren" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status)).ToContainTextAsync("Die Aktion wurde ausgeführt.");

        await visitor.Page.GotoAsync("/login");
        await visitor.Page.FillSignInAsync(address);
        await Expect(visitor.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("E-Mail oder Passwort ist falsch");

        await page.Button("Konto entsperren").ClickAsync();
        await Expect(page.Button("Konto sperren")).ToBeVisibleAsync();
        await visitor.Page.FillSignInAsync(address);
        await visitor.Page.ExpectPathAsync("/profile");
    }
}
```
Die Aktion „Konto sperren“ braucht eine höchstens 5 Minuten alte Anmeldung; dauert der Lauf länger, meldet sich der Test selbst erneut an statt das Fenster zu vergrößern.

- [x] **Step 6: Tastatur (Spec-Scenario)** – `KeyboardTests.cs`
```csharp
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class KeyboardTests
{
    private static async Task TabToAsync(IPage page, ILocator target)
    {
        for (var i = 0; i < 40; i++)
        {
            if (await target.EvaluateAsync<bool>("element => element === document.activeElement")) return;
            await page.Keyboard.PressAsync("Tab");
        }
        throw new InvalidOperationException($"Nicht per Tastatur erreichbar: {target}");
    }

    private static async Task EnterAsync(IPage page, ILocator field, string text)
    {
        await TabToAsync(page, field);
        await page.Keyboard.TypeAsync(text);
    }

    private static async Task ActivateAsync(IPage page, ILocator control)
    {
        await TabToAsync(page, control);
        await page.Keyboard.PressAsync("Enter");
    }

    [Test]
    public async Task RegisterAndSignIn_ByKeyboardOnly()
    {
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        var address = AccountFixture.NewAddress();

        await page.GotoAsync("/register");
        // Fehlerfall: Fokus auf dem Feld, die Meldung ist seine Beschreibung.
        await ActivateAsync(page, page.Button("Registrieren"));
        await Expect(page.Field("E-Mail-Adresse")).ToBeFocusedAsync();
        await Expect(page.Field("E-Mail-Adresse")).ToHaveAccessibleDescriptionAsync("Gib eine gültige E-Mail-Adresse ein.");

        await page.Keyboard.TypeAsync(address);
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Fast geschafft" })).ToBeFocusedAsync();

        var (accountId, token) = await AccountFixture.LinkAsync(address, AccountFixture.ConfirmationSubject, "confirm-email");
        await page.GotoAsync($"/confirm-email?accountId={Uri.EscapeDataString(accountId)}&token={Uri.EscapeDataString(token)}");
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByText("Dein Konto ist bestätigt.")).ToBeVisibleAsync();

        // 2FA vorbereiten; geprüft wird hier die Anmeldung.
        await page.SignInAsync(address);
        var (key, _) = await page.EnableTwoFactorAsync();
        await ActivateAsync(page, page.Button("Abmelden"));
        await page.ExpectPathAsync("/login");

        await EnterAsync(page, page.Field("E-Mail-Adresse"), address);
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Field("App-Code")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Field("App-Code")).ToHaveAccessibleDescriptionAsync("Gib einen Code ein.");
        await page.Keyboard.TypeAsync(Totp.Code(key, 1));
        await page.Keyboard.PressAsync("Enter");

        await page.ExpectPathAsync("/profile");
    }
}
```
Meldet `ToBeFocusedAsync` für die Überschrift etwas anderes, ist das Ergebnis maßgeblich: Prüfen, ob der Fokus sinnvoll liegt, und einen echten Mangel in der Anwendung beheben.

- [x] **Step 7: Sprache und Theme** – `PreferenceTests.cs`
```csharp
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class PreferenceTests
{
    private static Task<string> BackgroundAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    [Test]
    public async Task LanguageAndTheme_ApplyImmediately_AndSurviveReload()
    {
        await using var session = await Browsers.NewSessionAsync(ColorScheme.Light);
        var page = session.Page;
        await page.GotoAsync("/login");
        var light = await BackgroundAsync(page);

        await page.Field("Sprache").SelectOptionAsync("en");
        await page.GetByLabel("Appearance").SelectOptionAsync("dark");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
        var dark = await BackgroundAsync(page);
        await Assert.That(dark).IsNotEqualTo(light);

        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
        await Assert.That(await BackgroundAsync(page)).IsEqualTo(dark);
    }

    [Test]
    public async Task SystemTheme_FollowsTheOperatingSystem()
    {
        await using var session = await Browsers.NewSessionAsync(ColorScheme.Light);
        var page = session.Page;
        await page.GotoAsync("/login");
        var light = await BackgroundAsync(page);

        await page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });

        await Assert.That(await BackgroundAsync(page)).IsNotEqualTo(light);
    }
}
```
Die englische Beschriftung des Theme-Umschalters vorab mit `en.json` (`shell.theme`) abgleichen.
- [x] **Step 8:** `dotnet test --solution App.slnx` zweimal → grün. **Commit** `test(e2e): cover account, passkey, two-factor, admin, keyboard and preference flows`

---

### Task 6: Automatische Barrierefreiheitsprüfung

**Files:** Create: `Tests/E2E/AccessibilityTests.cs`

- [x] **Step 1: Test**
```csharp
using App.Specs.Support;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AccessibilityTests
{
    private static readonly AxeRunOptions Wcag = new()
    {
        RunOnly = new() { Type = "tag", Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] },
    };

    /// <summary>Befunde der aktuellen Ansicht: automatische Regeln und Umbruch bei 320 Pixeln (WCAG 1.4.10).</summary>
    private static async Task CheckAsync(IPage page, string view, List<string> findings)
    {
        var result = await page.RunAxe(Wcag);
        findings.AddRange(result.Violations.SelectMany(v =>
            v.Nodes.Select(n => $"{view}: {v.Id} {n.Target} – {v.Help}")));

        await page.SetViewportSizeAsync(320, 640);
        var width = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth");
        if (width > 320) findings.Add($"{view}: reflow, {width}px breit");
        await page.SetViewportSizeAsync(1280, 800);
    }

    private static async Task OpenAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task AnonymousPages_HaveNoViolations(ColorScheme scheme)
    {
        await using var session = await Browsers.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();

        foreach (var path in new[] { "/login", "/register", "/forgot-password",
            "/reset-password?accountId=x&token=y", "/confirm-email?accountId=x&token=y" })
        {
            await OpenAsync(page, path);
            await CheckAsync(page, $"{scheme} {path}", findings);
        }
        // Zustand mit Fehlermeldungen.
        await OpenAsync(page, "/register");
        await page.Button("Registrieren").ClickAsync();
        await CheckAsync(page, $"{scheme} /register mit Fehlern", findings);

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task ProfileViews_HaveNoViolations(ColorScheme scheme)
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();
        await page.SignInAsync(address);
        await Expect(page.Button("2FA einrichten")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Profil", findings);

        await page.Button("2FA einrichten").ClickAsync();
        await Expect(page.Field("App-Code")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} 2FA-Einrichtung", findings);
        var key = (await page.TwoFactorSection().Locator("p code").InnerTextAsync()).Trim();
        await page.Field("App-Code").FillAsync(Totp.Code(key));
        await page.Button("Aktivieren").ClickAsync();
        await CheckAsync(page, $"{scheme} Wiederherstellungscodes", findings);
        await page.Button("Ich habe die Codes gespeichert").ClickAsync();
        await page.Button("2FA deaktivieren").ClickAsync();
        await CheckAsync(page, $"{scheme} Dialog", findings);

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }

    [Test]
    [Arguments(ColorScheme.Light)]
    [Arguments(ColorScheme.Dark)]
    public async Task AdminViews_HaveNoViolations(ColorScheme scheme)
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await StrongAdmin.NewSessionAsync(scheme);
        var page = session.Page;
        var findings = new List<string>();

        await OpenAsync(page, "/admin/users");
        await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Kontoliste", findings);
        await page.Field("Suche nach E-Mail oder Anzeigename").FillAsync(address);
        await page.Button("Suchen").ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
        await Expect(page.Button("Konto sperren")).ToBeVisibleAsync();
        await CheckAsync(page, $"{scheme} Kontodetail", findings);
        await page.Button("Konto sperren").ClickAsync();
        await CheckAsync(page, $"{scheme} Admin-Dialog", findings);

        await Assert.That(string.Join("\n", findings)).IsEqualTo("");
    }
}
```
Weicht die API von `Deque.AxeCore` in 4.14.0 ab (Namen von `AxeRunOptions`/`RunOnly`), an die Paketsignaturen anpassen; Umfang der Prüfung bleibt gleich.
- [x] **Step 2:** `dotnet test --project Tests/E2E` und die Befundliste vollständig festhalten.
- [x] **Step 3: Befunde beheben.** Je Ursache (nicht je Fundstelle) ein Commit `fix(web): …`; der Axe-Test ist der rote Test. Regeln:
  - Kontrast über Bootstrap-CSS-Variablen in `src/web/src/styles.scss` korrigieren, für Hell **und** Dunkel prüfen; keine Änderungen in `node_modules`.
  - **Keine Regel abschalten und keine Elemente ausnehmen.** Ist ein Befund falsch-positiv oder nur durch eine Gestaltungsentscheidung lösbar, anhalten und mit Screenshot fragen.
- [x] **Step 4:** `npm run test:web && npm run build:web && dotnet test --solution App.slnx` → grün. **Commit** `test(e2e): check accessibility and reflow on every page`

---

### Task 7: Nachweis, dass jedes Scenario getestet ist

**Files:** Create: `Tests/spec-coverage.md`, `Tests/Domain.Tests/Repository/SpecCoverageTests.cs`

- [x] **Step 1: Failing Test**
```csharp
using System.Text.RegularExpressions;

namespace App.Domain.Tests.Repository;

/// <summary>Definition of Done: Jedes Scenario der Spec ist durch einen Test abgedeckt.</summary>
public partial class SpecCoverageTests
{
    [Test]
    public async Task EveryScenario_HasATest()
    {
        var scenarios = SpecScenario().Matches(RepositoryFiles.Read("UserStories/account-authentication.openspec.md"))
            .Select(m => m.Groups[1].Value.Trim()).ToList();
        var executable = Directory
            .EnumerateFiles(Path.Combine(RepositoryFiles.Root, "Tests/Specs/Features"), "*.feature")
            .SelectMany(f => FeatureScenario().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Value.Trim()).ToHashSet();
        var listed = Row().Matches(RepositoryFiles.Read("Tests/spec-coverage.md"))
            .ToDictionary(m => m.Groups[1].Value.Trim(), m => (File: m.Groups[2].Value, Name: m.Groups[3].Value));

        var missing = scenarios.Where(s => !executable.Contains(s) && !listed.ContainsKey(s));
        // Ein Verweis zählt nur, wenn Datei und Testname wirklich existieren.
        var broken = listed.Where(l => !File.Exists(Path.Combine(RepositoryFiles.Root, l.Value.File))
            || !RepositoryFiles.Read(l.Value.File).Contains(l.Value.Name)).Select(l => l.Key);
        var obsolete = listed.Keys.Where(k => !scenarios.Contains(k));

        await Assert.That(scenarios.Count).IsGreaterThan(70);
        await Assert.That(string.Join(" | ", missing)).IsEqualTo("");
        await Assert.That(string.Join(" | ", broken)).IsEqualTo("");
        await Assert.That(string.Join(" | ", obsolete)).IsEqualTo("");
    }

    [GeneratedRegex(@"^##### Scenario: (.+)$", RegexOptions.Multiline)]
    private static partial Regex SpecScenario();

    [GeneratedRegex(@"^\s*Scenario(?: Outline)?: (.+)$", RegexOptions.Multiline)]
    private static partial Regex FeatureScenario();

    [GeneratedRegex(@"^\| (.+?) \| `(.+?)` \| `(.+?)` \|\s*$", RegexOptions.Multiline)]
    private static partial Regex Row();
}
```
- [x] **Step 2:** `Tests/spec-coverage.md` zunächst **leer** anlegen (nur Überschrift) → Test FAIL mit den 9 fehlenden Scenarios.
- [x] **Step 3:** Datei füllen:
```markdown
# Abdeckung der Spec-Scenarios

Scenarios mit gleichnamigem Reqnroll-Scenario in `Tests/Specs/Features` stehen hier nicht.

| Scenario | Datei | Test |
|---|---|---|
| Anfrage ohne Schutz gegen Fälschung | `Tests/Api.Tests/RequestProtectionTests.cs` | `Post_WithoutAntiforgeryToken_IsRejected` |
| Zu viele Anfragen | `Tests/Api.Tests/RequestProtectionTests.cs` | `AnonymousAuthRequests_AboveLimit_AreRejected` |
| Anmeldung liegt zu lange zurück | `Tests/Api.Tests/RecentAuthenticationTests.cs` | `SensitiveChange_WithOldSignIn_RequiresReauthentication` |
| Gerät ohne Passkey-Unterstützung | `Tests/web/passkey-sign-in.spec.ts` | `Gerät ohne Passkey-Unterstützung` |
| Sprache als Besucher wechseln | `Tests/E2E/PreferenceTests.cs` | `LanguageAndTheme_ApplyImmediately_AndSurviveReload` |
| Theme wechseln | `Tests/E2E/PreferenceTests.cs` | `LanguageAndTheme_ApplyImmediately_AndSurviveReload` |
| Systemeinstellung folgen | `Tests/E2E/PreferenceTests.cs` | `SystemTheme_FollowsTheOperatingSystem` |
| Konfiguration nach der Ersteinrichtung | `Tests/Application.Tests/AdministrationTests.cs` | `WithExistingAdministrator_ConfigurationHasNoEffect` |
| Registrierung und Anmeldung per Tastatur | `Tests/E2E/KeyboardTests.cs` | `RegisterAndSignIn_ByKeyboardOnly` |
```
Je Verweis den genannten Test lesen und bestätigen, dass er **das Verhalten** des Scenarios prüft, nicht nur gleich heißt. Reicht er nicht, Test ergänzen. Dasselbe stichprobenartig für fünf gleichnamige Reqnroll-Scenarios (Given, When und Then gegen die Spec lesen).
- [x] **Step 4:** grün. **Commit** `test: prove that every spec scenario is covered`

---

### Task 8: Härtung

**Files:** Create: `src/Api/Security/SecurityHeaders.cs`, `Tests/Api.Tests/SecurityHeaderTests.cs`. Modify: `src/Api/Program.cs`, `src/Api/Security/AuthRateLimit.cs`, `src/Infrastructure/DependencyInjection.cs`, `src/web/src/index.html`, `Tests/Infrastructure.Tests/SessionSettingsTests.cs`, `Tests/Domain.Tests/Repository/TranslationTests.cs` (Nachbar: neue Datei `WebShellTests.cs`)

- [x] **Step 1: Failing Tests** – `SecurityHeaderTests.cs`
```csharp
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class SecurityHeaderTests
{
    private static readonly WebApplicationFactoryClientOptions Https = new() { BaseAddress = new Uri("https://localhost") };

    [Test]
    [Arguments("/api/auth/antiforgery")]
    [Arguments("/api/auth/me")]
    [Arguments("/gibt-es-nicht")]
    public async Task EveryResponse_CarriesProtectiveHeaders(string path)
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(Https);

        var response = await client.GetAsync(path);

        string Header(string name) => response.Headers.TryGetValues(name, out var values) ? string.Join(",", values)
            : response.Content.Headers.TryGetValues(name, out values) ? string.Join(",", values) : "";
        await Assert.That(Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        await Assert.That(Header("Referrer-Policy")).IsEqualTo("no-referrer");
        await Assert.That(Header("X-Frame-Options")).IsEqualTo("DENY");
        await Assert.That(Header("Content-Security-Policy")).IsEqualTo("default-src 'none'; frame-ancestors 'none'");
        if (path.StartsWith("/api", StringComparison.Ordinal))
            await Assert.That(Header("Cache-Control")).Contains("no-store");
    }

    [Test]
    public async Task OutsideDevelopment_ARaisedRateLimitStopsTheStart()
    {
        // Grundkonfiguration mitgeben: appsettings.Development.json gilt hier nicht, und ohne sie
        // scheiterte der Start schon aus anderem Grund.
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("App:PublicUrl", "https://app.test").UseSetting("Passkeys:ServerDomain", "app.test")
            .UseSetting("RateLimit:PermitLimit", "21"));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient(Https));

        await Assert.That(error.Message).Contains("RateLimit:PermitLimit");
    }
}
```
In `SessionSettingsTests`:
```csharp
    // Die Spec verlangt, dass Sitzungen binnen 1 Minute enden; keine Einstellung darf das lockern.
    [Test]
    public async Task ALongerRevalidationInterval_IsRefused()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Auth:SecurityStampInterval", "00:01:01")]).Build();

        await Assert.That(() => new ServiceCollection().AddAccountSessions(configuration))
            .Throws<InvalidOperationException>();
    }
```
`Tests/Domain.Tests/Repository/WebShellTests.cs`
```csharp
namespace App.Domain.Tests.Repository;

public class WebShellTests
{
    // Bestätigungs- und Reset-Links tragen Tokens in der Adresse.
    [Test]
    public async Task Frontend_SendsNoReferrer() => await Assert.That(RepositoryFiles.Read("src/web/src/index.html"))
        .Contains("<meta name=\"referrer\" content=\"no-referrer\">");
}
```
- [x] **Step 2:** → FAIL.
- [x] **Step 3: Implementierung** – `SecurityHeaders.cs`
```csharp
namespace App.Api.Security;

/// <summary>Die API liefert nur Daten. Header für die ausgelieferte Oberfläche setzt produktiv deren Host.</summary>
public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            // OnStarting greift auch für Antworten des Exception Handlers.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
                headers.XFrameOptions = "DENY";
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                if (context.Request.Path.StartsWithSegments("/api")) headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            await next(context);
        });
}
```
`Program.cs`: direkt nach `var app = builder.Build();`:
```csharp
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    AuthRateLimit.EnsureNotRaised(app.Configuration);
    app.UseHsts();
}
```
`AuthRateLimit`:
```csharp
    private const int DefaultLimit = 20;

    /// <summary>Ein höheres Limit ist nur für Tests und Entwicklung gedacht.</summary>
    public static void EnsureNotRaised(IConfiguration configuration)
    {
        if (configuration.GetValue("RateLimit:PermitLimit", DefaultLimit) > DefaultLimit)
            throw new InvalidOperationException("RateLimit:PermitLimit darf außerhalb von Development höchstens 20 sein.");
    }
```
und in `PerSource` `DefaultLimit` verwenden. `AddAccountSessions`, vor dem `Configure<SecurityStampValidatorOptions>`:
```csharp
        var interval = configuration.GetValue("Auth:SecurityStampInterval", TimeSpan.FromMinutes(1));
        if (interval <= TimeSpan.Zero || interval > TimeSpan.FromMinutes(1))
            throw new InvalidOperationException("Auth:SecurityStampInterval muss größer als 0 und höchstens 1 Minute sein.");
```
und `interval` im `Configure` verwenden. `index.html` nach dem Viewport-Meta: `<meta name="referrer" content="no-referrer">`.
- [x] **Step 4:** `dotnet test --solution App.slnx` → grün. **Commit** `feat(security): add response headers and bound security settings`

---

### Task 9: Security-Review

**Files:** Create: `docs/security/review-2026-11.md`, `docs/security/production-checklist.md`

- [x] **Step 1:** Skill `code-review-dotnet-ts-angular` auf `git diff main...HEAD` anwenden; zusätzlich den gesamten Code, wo ein Pfad außerhalb des Diffs liegt.
- [x] **Step 2: Scans:** `dotnet list App.slnx package --vulnerable --include-transitive`, `npm audit`; Suche nach Secrets in **allen Commits**:
```bash
git log -p main..HEAD main | grep -n -I -E 'BEGIN [A-Z ]*PRIVATE KEY|(api[_-]?key|client[_-]?secret|connectionstring)["'"'"' ]*[:=]["'"'"' ]*[A-Za-z0-9+/=_;-]{12,}' | head -50
git ls-files | grep -i -E '\.(pem|pfx|key|p12|env)$|secrets\.json'
```
Jeden Treffer bewerten. Testpasswörter in `Tests/` sind erwartet.
- [x] **Step 3: Matrix:** Für **jeden** Endpoint aus `EndpointDataSource` festhalten: anonym oder angemeldet, Antiforgery, Rate Limit, frische Anmeldung, Admin-Policy, Faktorschutz. Jeden anonymen Endpoint ohne Rate Limit und jede ändernde Funktion ohne frische Anmeldung begründen oder als Befund führen.
- [x] **Step 4: Fehlerpfade (die Lücke, durch die der Log-Fehler unentdeckt blieb).** Mit `aspire run` und nur Wegwerfkonten:
  1. PostgreSQL-Container anhalten (`docker pause`), jeden ändernden Endpoint mit Passwort, Code, Token bzw. Passkey-Antwort aufrufen, Container fortsetzen (`docker unpause`).
  2. Mailpit anhalten, Wiederherstellung und Registrierung auslösen, warten bis alle Wiederholungen scheitern, fortsetzen.
  3. API-Log nach jedem verwendeten Passwort, Code, Token, Link, 2FA-Schlüssel, Cookie-Wert und jeder Testadresse durchsuchen. Antworten dürfen keine Stacktraces enthalten.
  4. Auch Traces im Aspire-Dashboard auf Query-Strings und Attribute mit diesen Werten prüfen.
- [x] **Step 5 (nur nach ausdrücklicher Zustimmung): Unabhängiges Review.** Einen Subagenten **ohne** diesen Verlauf (`sec-agent`) beauftragen, nur lesend: `git diff main...HEAD`, Spec, ADRs; Aufgabe: ausnutzbare Schwachstellen mit Datei, Zeile und Angriffsweg. Jeden Befund selbst nachprüfen, bevor er übernommen wird.
- [x] **Step 6: Befunde.** Jeder bestätigte Befund wird zuerst durch einen roten Test oder eine reproduzierbare Probe belegt. **Critical und High beheben** (je ein Commit). Medium und Low im Bericht mit Empfehlung führen und dem User zur Entscheidung vorlegen. Erfordert eine Behebung eine Änderung der Spec, vorher fragen.
- [x] **Step 7:** `production-checklist.md` mit diesem Inhalt anlegen, ergänzt um Befunde:
```markdown
# Vor einem Produktivbetrieb

Ein Produktions-Deployment ist nicht Teil der Spec. Ohne diese Punkte ist die Anwendung nicht dafür bereit.

- **Data-Protection-Schlüssel** gesichert und für alle Instanzen gemeinsam ablegen (sonst sind 2FA-Schlüssel nach einem Verlust unbrauchbar).
- **ForwardedHeaders** mit bekannten Proxies; sonst teilen sich alle Besucher ein Rate Limit. Das Limit gilt je Instanz.
- **Host der Oberfläche:** Content-Security-Policy, HSTS, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors`.
- **`App:PublicUrl` und `Passkeys:ServerDomain`** auf die echte Domain setzen. Eine spätere Änderung der Domain macht Passkeys unbrauchbar.
- **Mail:** echter Versand über TLS mit Anmeldedaten aus einem Secret Store; dauerhafte Zustellung (Outbox).
- **Datenbank:** Migrationen im Deployment ausführen, Verbindung verschlüsseln, Sicherungen.
- **Administration:** `Admin:InitialEmail` nach der Einrichtung entfernen, mindestens zwei Administratoren mit starkem Faktor. Das Admin-Protokoll gegen Änderungen durch Datenbankzugriff absichern.
- **Logs und Telemetrie:** Zugriffsschutz und Aufbewahrungsdauer festlegen.
- **Bootstrap 6** ist eine Alpha-Version (ADR 0004).
```
`review-2026-11.md`: Umfang, Vorgehen, Matrix, Ergebnis der Fehlerpfade, Befunde mit Schwere und Status, ob ein unabhängiges Review stattfand.
- [x] **Step 8: Commit** `docs(security): record review and production checklist`

---

### Task 10: OpenAPI

**Files:** Create: `src/Api/OpenApi/ApiDocumentation.cs`, `Tests/Api.Tests/OpenApiTests.cs`. Modify: `src/Api/Api.csproj`, `Directory.Packages.props`, `src/Api/Program.cs`, alle Dateien in `src/Api/Endpoints`, `src/Api/Security/AntiforgeryProtection.cs`

- [x] **Step 1: Failing Test** – die Tabelle ist der Vertrag.
```csharp
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class OpenApiTests
{
    private const string Actions = "204,400,401,403,404,409";

    private static readonly string[] Contract =
    [
        "GET /api/auth/antiforgery 204,429",
        "POST /api/auth/register 202,400,429",
        "POST /api/auth/confirm-email 204,400,429",
        "POST /api/auth/resend-confirmation 202,400,429",
        "POST /api/auth/login 200,204,400,401,403,429",
        "POST /api/auth/login/two-factor 204,400,401,429",
        "POST /api/auth/login/recovery-code 204,400,401,429",
        "POST /api/auth/logout 204,400,401",
        "GET /api/auth/me 200,401",
        "POST /api/auth/forgot-password 202,400,429",
        "POST /api/auth/reset-password 204,400,429",
        "POST /api/auth/change-password 204,400,401,429",
        "GET /api/profile 200,401",
        "PUT /api/profile/display-name 204,400,401",
        "PUT /api/profile/preferences 204,400,401",
        "GET /api/auth/two-factor 200,401",
        "POST /api/auth/two-factor/setup 200,400,401,403,409",
        "POST /api/auth/two-factor/enable 200,400,401,403",
        "POST /api/auth/two-factor/disable 204,400,401,403,409",
        "POST /api/auth/two-factor/recovery-codes 200,400,401,403,409",
        "POST /api/auth/passkeys/request-options 200,400,429",
        "POST /api/auth/passkeys/sign-in 204,400,401,429",
        "GET /api/auth/passkeys 200,401",
        "PUT /api/auth/passkeys/{id} 204,400,401,404",
        "POST /api/auth/passkeys/creation-options 200,400,401,403,409",
        "POST /api/auth/passkeys/register 204,400,401,403,409",
        "DELETE /api/auth/passkeys/{id} 204,400,401,403,404",
        "POST /api/admin/users/search 200,400,401,403",
        "GET /api/admin/users/{id} 200,401,403,404",
        $"PUT /api/admin/users/{{id}}/administrator {Actions}",
        $"DELETE /api/admin/users/{{id}}/administrator {Actions}",
        $"POST /api/admin/users/{{id}}/block {Actions}",
        $"POST /api/admin/users/{{id}}/unblock {Actions}",
        $"POST /api/admin/users/{{id}}/reset-two-factor {Actions}",
        $"POST /api/admin/users/{{id}}/resend-confirmation {Actions}",
    ];

    private static WebApplicationFactory<Program> Factory(string environment) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment(environment)
            .UseSetting("App:PublicUrl", "https://app.test").UseSetting("Passkeys:ServerDomain", "app.test"));

    private static async Task<List<(string Method, string Path, JsonElement Operation)>> OperationsAsync()
    {
        await using var factory = Factory("Development");
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        return [.. document.RootElement.GetProperty("paths").EnumerateObject().SelectMany(path =>
            path.Value.EnumerateObject().Select(op => (op.Name.ToUpperInvariant(), path.Name, op.Value.Clone())))];
    }

    [Test]
    public async Task Document_DescribesEveryEndpoint_WithItsResponses()
    {
        var actual = (await OperationsAsync()).Select(o => $"{o.Method} {o.Path} " +
            string.Join(",", o.Operation.GetProperty("responses").EnumerateObject().Select(r => r.Name).Order()));

        await Assert.That(string.Join("\n", actual.Order())).IsEqualTo(string.Join("\n", Contract.Order()));
    }

    [Test]
    public async Task EveryOperation_HasASummary_AndNamesItsProtection()
    {
        var findings = new List<string>();
        foreach (var (method, path, operation) in await OperationsAsync())
        {
            if (!operation.TryGetProperty("summary", out var summary) || string.IsNullOrWhiteSpace(summary.GetString()))
                findings.Add($"{method} {path}: keine Beschreibung");
            var needsSession = operation.GetProperty("responses").TryGetProperty("401", out _)
                && !path.Contains("login") && !path.EndsWith("/sign-in", StringComparison.Ordinal);
            if (needsSession != operation.TryGetProperty("security", out _))
                findings.Add($"{method} {path}: Angabe zur Sitzung stimmt nicht");
            var hasToken = operation.TryGetProperty("parameters", out var parameters)
                && parameters.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "X-XSRF-TOKEN");
            if ((method != "GET") != hasToken) findings.Add($"{method} {path}: Antiforgery-Angabe stimmt nicht");
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [Test]
    public async Task OutsideDevelopment_TheDocumentIsNotServed()
    {
        await using var factory = Factory("Production");
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/openapi/v1.json");

        await Assert.That(response.StatusCode).IsNotEqualTo(HttpStatusCode.OK);
    }
}
```
In `SecureByDefaultTests.Endpoints_RequireSession_ExceptExplicitlyAnonymous` ändert sich nichts: die Route des Dokuments ist ausdrücklich anonym und nur in Development vorhanden.
- [x] **Step 2:** → FAIL.
- [x] **Step 3:** `<PackageVersion Include="Microsoft.AspNetCore.OpenApi" Version="11.0.0" />` und `<PackageReference Include="Microsoft.AspNetCore.OpenApi" />` in `Api.csproj`. Verlangt die Wiederherstellung einen Download, vorher Paket, Quelle und Größe nennen und fragen.

`ApiDocumentation.cs`
```csharp
using App.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace App.Api.OpenApi;

public static class ApiDocumentation
{
    private const string Session = "sessionCookie";

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[Session] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = "__Host-session",
                    Description = "Sitzungscookie nach der Anmeldung.",
                };
                return Task.CompletedTask;
            });
            // Was aus dem Schutz eines Endpoints folgt, steht nur hier und nicht an jedem Endpoint.
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                var anonymous = metadata.OfType<IAllowAnonymous>().Any();
                if (context.Description.HttpMethod is not "GET")
                {
                    Add(operation, "400", "Ungültige Eingabe oder fehlender Antiforgery-Nachweis.");
                    operation.Parameters ??= [];
                    operation.Parameters.Add(new OpenApiParameter
                    {
                        Name = "X-XSRF-TOKEN", In = ParameterLocation.Header, Required = true,
                        Description = "Wert des Cookies XSRF-TOKEN aus GET /api/auth/antiforgery.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    });
                }
                if (metadata.OfType<EnableRateLimitingAttribute>().Any()) Add(operation, "429", "Zu viele Anfragen.");
                if (!anonymous)
                {
                    Add(operation, "401", "Keine gültige Sitzung.");
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(Session, context.Document)] = [],
                    });
                }
                if (metadata.OfType<IAuthorizeData>().Any(a => a.Policy == AdminAccess.Policy))
                    Add(operation, "403", "Nur Administratoren mit starker, bei Änderungen frischer Anmeldung.");
                return Task.CompletedTask;
            });
        });

    private static void Add(OpenApiOperation operation, string status, string description)
    {
        operation.Responses ??= [];
        operation.Responses.TryAdd(status, new OpenApiResponse { Description = description });
    }
}
```
(Weicht die Schnittstelle von `Microsoft.OpenApi` 3.11 ab, an die Signaturen anpassen; der Test legt das Ergebnis fest.)

`Program.cs`: `builder.Services.AddApiDocumentation();` und nach den anderen Mappings `if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();`.

Antworten, die nur ein anonymes Objekt sind, bekommen Typen in `SessionEndpoints`/`TwoFactorEndpoints` und werden dort auch zurückgegeben (JSON bleibt gleich):
```csharp
public record TwoFactorRequiredResponse(bool TwoFactorRequired);
public record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);
```
An jeden Endpoint diese Aufrufe anhängen (400, 401, 429 und die Admin-403 ergänzt der Transformer; `P(x)` steht für `.ProducesProblem(x)`):

| Endpoint | Anhängen |
|---|---|
| antiforgery | `.WithSummary("Antiforgery-Token als Cookie ausstellen").Produces(204)` |
| register | `.WithSummary("Konto anlegen; die Antwort verrät nicht, ob die Adresse vergeben ist").Produces(202).ProducesValidationProblem()` |
| confirm-email | `.WithSummary("Adresse mit Link und Passwort bestätigen").Produces(204)` |
| resend-confirmation | `.WithSummary("Bestätigung erneut anfordern").Produces(202)` |
| login | `.WithSummary("Mit Passwort anmelden").Produces(204).Produces<TwoFactorRequiredResponse>(200).P(401).P(403)` |
| login/two-factor | `.WithSummary("Zweiten Faktor mit App-Code bestätigen").Produces(204).P(401)` |
| login/recovery-code | `.WithSummary("Zweiten Faktor mit Wiederherstellungscode bestätigen").Produces(204).P(401)` |
| logout | `.WithSummary("Abmelden").Produces(204)` |
| me | `.WithSummary("Angemeldetes Konto").Produces<Profile>(200)` |
| forgot-password | `.WithSummary("Wiederherstellung anfordern").Produces(202)` |
| reset-password | `.WithSummary("Passwort mit Link neu setzen").Produces(204)` |
| change-password | `.WithSummary("Eigenes Passwort ändern").Produces(204)` |
| GET profile | `.WithSummary("Eigenes Profil lesen").Produces<Profile>(200)` |
| display-name | `.WithSummary("Anzeigenamen ändern").Produces(204)` |
| preferences | `.WithSummary("Sprache und Theme speichern").Produces(204)` |
| GET two-factor | `.WithSummary("Status der 2FA").Produces<TwoFactorStatus>(200)` |
| two-factor/setup | `.WithSummary("2FA-Einrichtung beginnen").Produces<AuthenticatorSetup>(200).P(403).P(409)` |
| two-factor/enable | `.WithSummary("2FA aktivieren").Produces<RecoveryCodesResponse>(200).P(403)` |
| two-factor/disable | `.WithSummary("2FA deaktivieren").Produces(204).P(403).P(409)` |
| two-factor/recovery-codes | `.WithSummary("Neue Wiederherstellungscodes").Produces<RecoveryCodesResponse>(200).P(403).P(409)` |
| request-options | `.WithSummary("WebAuthn-Optionen zur Anmeldung").Produces<System.Text.Json.JsonElement>(200)` |
| sign-in | `.WithSummary("Mit Passkey anmelden").Produces(204).P(401)` |
| GET passkeys | `.WithSummary("Eigene Passkeys auflisten").Produces<IReadOnlyList<PasskeyInfo>>(200)` |
| PUT passkeys/{id} | `.WithSummary("Passkey umbenennen").Produces(204).P(404)` |
| creation-options | `.WithSummary("WebAuthn-Optionen zur Registrierung").Produces<System.Text.Json.JsonElement>(200).P(403).P(409)` |
| passkeys/register | `.WithSummary("Passkey speichern").Produces(204).P(403).P(409)` |
| DELETE passkeys/{id} | `.WithSummary("Passkey löschen").Produces(204).P(403).P(404)` |
| admin search | `.WithSummary("Konten suchen, seitenweise").Produces<AccountPage>(200)` |
| admin GET {id} | `.WithSummary("Kontodetails ohne Geheimnisse").Produces<AccountDetails>(200).P(404)` |
| PUT administrator | `.WithSummary("Rolle Administrator vergeben").Produces(204).P(404).P(409)` |
| DELETE administrator | `.WithSummary("Rolle Administrator entziehen").Produces(204).P(404).P(409)` |
| block | `.WithSummary("Konto administrativ sperren").Produces(204).P(404).P(409)` |
| unblock | `.WithSummary("Administrative und automatische Sperre aufheben").Produces(204).P(404).P(409)` |
| reset-two-factor | `.WithSummary("2FA eines Kontos zurücksetzen").Produces(204).P(404).P(409)` |
| resend-confirmation (admin) | `.WithSummary("Bestätigung erneut senden").Produces(204).P(404).P(409)` |

Für `.ProducesProblem(400)` gilt: `ProducesValidationProblem()` nur bei `register`; sonst genügt der Transformer.
- [x] **Step 4:** grün; `aspire run`, `/openapi/v1.json` der API abrufen und stichprobenartig mit dem Verhalten vergleichen.
- [x] **Step 5: Commit** `docs(api): describe all endpoints with openapi`

---

### Task 11: Abschluss

- [x] **Step 1:** README: E2E-Tests (Voraussetzung installiertes Chrome, `E2E_BROWSER_CHANNEL`), OpenAPI-Adresse, Verweise auf Review und Produktionscheckliste. Skills `qa-agent` (E2E-Erfahrungen) und `ux-agent` (a11y-Befunde) um tatsächlich Gemessenes ergänzen.
- [x] **Step 2:** `dotnet build App.slnx --no-incremental`, `dotnet test --solution App.slnx` **dreimal**, `npm run test:web`, `npm run build:web`, `npm audit`, NuGet-Prüfung. Schlägt ein Lauf nur gelegentlich fehl, Ursache klären statt wiederholen.
- [x] **Step 3: Browser:** Jede Seite einmal von Hand per Tastatur (Reihenfolge, sichtbarer Fokus, Sprunglink, Dialoge) in Hell und Dunkel; das kann kein automatischer Test vollständig prüfen.
- [x] **Step 4:** Spec: Tasks 11–13 abhaken; in der Definition of Done **nur** nachgewiesene Punkte abhaken. ADRs bei abweichenden Entscheidungen ergänzen. Ergebnisse und Abweichungen unten in diesem Plan notieren. **Commit** `docs: record stage 7 results`
- [x] **Step 5:** Dem User die manuellen Prüfungen nennen, die niemand außer ihm durchführen kann: Passkey mit echtem Gerät (Safari, iPhone, Sicherheitsschlüssel), 2FA mit echter Authenticator-App, Screenreader (VoiceOver).
- [ ] **Step 6 (erst nach ausdrücklicher Abnahme durch den User, eigener Auftrag):** Requirements nach `UserStories/specs/{account-authentication,user-profile,user-administration}.openspec.md` übernehmen, Change nach `UserStories/archive/YYYY-MM-DD-account-authentication.openspec.md` verschieben, Status `archived`, `Tests/spec-coverage.md` und `SpecCoverageTests` auf die neuen Pfade umstellen. Merge nach `main` und Push sind gesondert zu entscheiden.

---

## Bewusst nicht in diesem Plan
Produktions-Deployment, CI/CD, Verkleinerung des Startbundles (rund 714 kB bei 500 kB Budget; kein Spec-Punkt), E2E in Firefox oder Safari (virtueller Authenticator nur in Chromium), Lasttests.

## Bekannte Grenzen
- Axe findet nur einen Teil der WCAG-Verstöße. Ein grüner Lauf ist **kein** Nachweis der Konformität.
- Der virtuelle Authenticator ersetzt keine Prüfung mit echten Geräten.
- Die E2E-Tests hängen vom installierten Chrome ab; ein Update kann ihr Verhalten ändern.
- Ein Selbst-Review übersieht leicht die eigenen Annahmen. Der Log-Fehler blieb so über vier Stufen unentdeckt.

---

## Abweichungen und Ergebnisse der Ausführung (2026-11-25/26)
- **Downloads:** neu im Cache `Microsoft.Playwright` 1.65.1 (entpackt 911 MB), `Deque.AxeCore.Playwright`/`Commons` 4.14.0, `System.IO.Abstractions` 17.0.24, `Newtonsoft.Json` 13.0.1. Kein Browser-Download; OpenAPI kam aus dem Cache. Keine bekannten Schwachstellen.
- **E2E-Probe:** installiertes Chrome, Dev-Zertifikat und virtueller Authenticator funktionieren, auch mit Conditional UI.
- **Wertloser Test gefunden:** Der Conditional-UI-Test blieb ohne Conditional UI grün (wartete auf eine schon geltende Adresse). Er wartet jetzt auf die erfolgreiche Passkey-Anmeldung. Gegenprobe mit sieben eingebauten Fehlern: alle erkannt.
- **axe:** Kontrast der Stufe 500 (3,56:1) bei gefüllten Buttons und Links in beiden Themes; seitliches Scrollen bei 320 px in Profil und Kontodetail. Behoben; keine Regel abgeschaltet, kein Element ausgenommen.
- **Manuell gefunden, von axe nicht erfasst:** dunkler Pfeil der Auswahlfelder bei „System“ auf dunklem Betriebssystem. Behoben mit Test.
- **Security-Review:** Eigene Prüfung ohne Fund (auch Fehlerpfade mit angehaltener Datenbank und Mailserver: 30 markierte Werte, kein Treffer). Das **unabhängige Review** fand 1 High, 3 Medium, 5 Low. H1, M1 und M2 gegen die Anwendung bestätigt, die übrigen am Code. **H1 behoben**; er entstand mit dem Auffrischen der Sitzung, das auch mein Fix aus Plan 5 betraf, und war von keinem eigenen Review erkannt worden. Der in Plan 4 als geprüft gemeldete Replay-Schutz für App-Codes ist umgehbar (M2, offen). Bericht: `docs/security/review-2026-11.md`.
- **Reihenfolge:** Task 10 lief, während das unabhängige Review auf einer eigenen Kopie des Standes `c47a490` arbeitete.
- **Manuelle Tastaturprüfung (Task 11):** Anmeldung (dunkel, System), Registrierung samt Sprunglink und Fehlerfokus (hell), Profil (dunkel); Administration und Dialoge bereits in Stufe 6. **Nicht von Hand geprüft:** Passwort vergessen, Zurücksetzen, Bestätigung und der Schritt zweiter Faktor; diese deckt die Automatik ab.
- **Prüfstand:** Build ohne Warnungen; 322 .NET-Tests in 3 Läufen grün, nach der letzten Korrektur 323 in 1 Lauf; 128 Angular-Tests; Web-Build erfolgreich (Startbundle rund 715 kB, Budget 500 kB); `npm audit` und NuGet ohne Befund.
- **Offen:** M1–M3 und L1–L5; Task 11 Step 6 (Archivieren) erst nach Abnahme; Prüfung mit echtem Authenticator, echter Authenticator-App und Screenreader.

