# Anmeldung, Sitzung und Passwort-Wiederherstellung (Plan 3 von 7) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bestätigte Konten melden sich mit Passwort an und ab, erreichen eine geschützte Profilseite und setzen ein vergessenes Passwort zurück.

**Architecture:** Zwei neue Application-Schnittstellen: `ICredentialService` (Prüfen, Wiederherstellen) und `ISessionService` (Sitzung starten/beenden). Identity bleibt in der Infrastructure. Die API ersetzt das Platzhalter-Cookie-Schema durch das Identity-Cookie. Angular erhält `SessionService`, Guard und drei Seiten plus Profil-Platzhalter.

**Tech Stack:** wie Plan 2, keine neuen Pakete.

**Spec:** `UserStories/account-authentication.openspec.md` — Requirements „Anmeldung mit Passwort“, „Sitzung und geschützte Bereiche“, „Passwort-Wiederherstellung“; Spec-Tasks 5 und 6.

## Global Constraints
- Branch `feature/account-authentication`, Conventional Commits, Warnungen sind Fehler.
- 5 Fehlversuche in Folge → 15 Minuten automatische Sperre.
- Fehlermeldungen unterscheiden **nicht** zwischen unbekannter Adresse, falschem Passwort und Sperre. „Unbestätigt“ erscheint nur bei richtigem Passwort.
- Sitzung: Cookie `__Host-session`, HttpOnly, Secure, SameSite=Strict, 8 h gleitend, nicht persistent.
- Wiederherstellungslink: einmal verwendbar, 1 h. Zurücksetzen beendet Sitzungen innerhalb 1 Minute und hebt die automatische Sperre auf.
- Alle Endpoints standardmäßig geschützt; anonyme POSTs mit Antiforgery und Rate Limit.
- Links nur aus `App:PublicUrl`. Keine Passwörter, Tokens oder Links im Log.
- Alle sichtbaren Texte DE und EN.

## Vorab geprüft (Probe mit .NET 11)
| Beobachtung | Folge |
|---|---|
| `CheckPasswordSignInAsync` liefert für ein unbestätigtes Konto mit **falschem** Passwort `NotAllowed` und zählt **keinen** Fehlversuch | `PasswordSignInAsync`/`CheckPasswordSignInAsync` werden **nicht** verwendet: sie verraten Konten und umgehen die Sperre |
| Gesperrtes Konto liefert `LockedOut` ohne Passwortprüfung | eigene Prüfung, die dabei trotzdem Hash-Zeit verbraucht |
| `ISecurityStampValidator` wird von `AddSignInManager` registriert | Sitzungsende über Security Stamp möglich |

## Voraussetzungen
Keine Downloads. Freigabe nötig für die Commits.

## Dateistruktur
```
src/Application/Abstractions/{ICredentialService,ISessionService}.cs
src/Application/Features/Session/SignInWithPassword.cs
src/Application/Features/Recovery/{RequestPasswordReset,ResetPassword}.cs
src/Infrastructure/Identity/{CredentialService,SessionService,PasswordResetTokenProvider}.cs
src/Api/Endpoints/{SessionEndpoints,RecoveryEndpoints}.cs
src/web/src/app/core/{session.service,auth.guard,return-url}.ts
src/web/src/app/features/session/{login.page,profile.page}.ts(+html)
src/web/src/app/features/recovery/{forgot-password.page,reset-password.page}.ts(+html)
```

---

### Task 1: Use Cases für Anmeldung und Wiederherstellung

**Files:** Create `ICredentialService.cs`, `ISessionService.cs`, `SignInWithPassword.cs`, `RequestPasswordReset.cs`, `ResetPassword.cs`; Modify `AccountMail.cs`, `MailTexts.cs`, `Tests/Application.Tests/Fakes.cs`; Test `Tests/Application.Tests/{SignInTests,RecoveryTests}.cs`

**Interfaces (Produces):**
```csharp
public interface ICredentialService
{
    Task<bool> IsLockedAsync(AccountRef account);
    Task<bool> CheckPasswordAsync(AccountRef account, string password);
    /// <summary>Zählt einen Fehlversuch. true, wenn genau dadurch die Sperre begonnen hat.</summary>
    Task<bool> RegisterFailureAsync(AccountRef account);
    Task ResetFailuresAsync(AccountRef account);
    Task<string> CreatePasswordResetTokenAsync(AccountRef account);
    Task<PasswordResetOutcome> ResetPasswordAsync(string accountId, string token, string newPassword);
}
public enum PasswordResetStatus { Succeeded, InvalidLink, InvalidPassword }
/// <summary>Account nur bei Succeeded, Errors nur bei InvalidPassword.</summary>
public record PasswordResetOutcome(PasswordResetStatus Status, AccountRef? Account, IReadOnlyList<string> Errors);

public interface ISessionService
{
    Task StartAsync(string accountId);
    Task EndAsync();
}

public record SignInWithPassword(string? Email, string? Password);
public record SignInAllowed(string AccountId);
public record SignInUnconfirmed;
public record SignInDenied;
public union SignInOutcome(SignInAllowed, SignInUnconfirmed, SignInDenied);

public record RequestPasswordReset(string? Email);
public record ResetPassword(string? AccountId, string? Token, string? Password);
```
`AccountMailKind` erhält `LockedOut`, `PasswordReset`, `PasswordChanged`.

- [x] **Step 1:** `FakeAccounts` implementiert zusätzlich `ICredentialService`: Passwort je Konto aus `NewAccount` merken; `RegisterFailureAsync` zählt, sperrt beim 5. und liefert nur dann `true`; `ResetFailuresAsync` setzt den Zähler auf 0; `CreatePasswordResetTokenAsync` liefert `"reset-tok"`; `ResetPasswordAsync` liefert `InvalidLink` bei anderem Token, `InvalidPassword` mit `["password.tooShort"]` bei Länge < 12, sonst `Succeeded`, ändert das Passwort und hebt die Sperre auf. `SpendPasswordHashTime` zählt weiter `HashSpent`.
- [x] **Step 2: Failing Tests**
```csharp
public class SignInTests
{
    private const string Right = "ein-langes-passwort";
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();

    private Task<SignInOutcome> SignIn(string email, string password) =>
        SignInWithPasswordHandler.Handle(new(email, password), _accounts, _accounts, _outbox);

    private static string Name(SignInOutcome outcome) => outcome switch
    {
        SignInAllowed => "allowed",
        SignInUnconfirmed => "unconfirmed",
        SignInDenied => "denied",
    };

    [Test]
    public async Task ConfirmedAccount_WithRightPassword_IsAllowed()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await Assert.That(Name(await SignIn("a@example.test", Right))).IsEqualTo("allowed");
    }

    [Test]
    [Arguments("unbekannt@example.test")]
    [Arguments("keine-adresse")]
    [Arguments("a@example.test")]
    public async Task WrongCredentials_AreDenied_AndSpendHashTimeWithoutAccount(string email)
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await Assert.That(Name(await SignIn(email, "falsches-passwort"))).IsEqualTo("denied");
        await Assert.That(_accounts.HashSpent).IsEqualTo(email == "a@example.test" ? 0 : 1);
    }

    [Test]
    public async Task Unconfirmed_IsOnlyRevealedWithRightPassword()
    {
        _accounts.Add("u@example.test", Right, confirmed: false);
        await Assert.That(Name(await SignIn("u@example.test", "falsches-passwort"))).IsEqualTo("denied");
        await Assert.That(_accounts.Failures("u@example.test")).IsEqualTo(1);
        await Assert.That(Name(await SignIn("u@example.test", Right))).IsEqualTo("unconfirmed");
    }

    [Test]
    public async Task FifthFailure_Locks_NotifiesOnce_AndBlocksRightPassword()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        for (var i = 0; i < 7; i++) await SignIn("a@example.test", "falsches-passwort");

        await Assert.That(Name(await SignIn("a@example.test", Right))).IsEqualTo("denied");
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.LockedOut)).IsEqualTo(1);
        await Assert.That(_accounts.Failures("a@example.test")).IsEqualTo(5);
    }

    [Test]
    public async Task SuccessfulSignIn_ResetsFailures()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await SignIn("a@example.test", "falsches-passwort");
        await SignIn("a@example.test", Right);
        await Assert.That(_accounts.Failures("a@example.test")).IsEqualTo(0);
    }
}
```
`RecoveryTests`: (a) `RequestPasswordResetHandler` sendet für unbekannte, ungültige und unbestätigte Adresse nichts, für ein bestätigtes Konto genau eine Mail `PasswordReset` mit Link `https://app.test/reset-password?accountId=…&token=reset-tok`; (b) `ResetPasswordHandler` bei `Succeeded` sendet genau eine Mail `PasswordChanged`; (c) bei falschem Token und bei zu kurzem Passwort keine Mail, Status entsprechend; (d) fehlende Felder → `InvalidLink`.
`FakeAccounts` erhält dafür `void Add(string email, string password, bool confirmed)` und `int Failures(string email)`.
- [x] **Step 3:** rot sehen.
- [x] **Step 4: Implementierung**
```csharp
public static class SignInWithPasswordHandler
{
    public static async Task<SignInOutcome> Handle(SignInWithPassword command,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox)
    {
        var password = command.Password ?? "";
        var account = EmailAddress.TryCreate(command.Email, out var email)
            ? await accounts.FindByEmailAsync(email) : null;

        // Überlange Eingaben begrenzen die Hash-Last.
        if (account is null || password.Length > 128 || await credentials.IsLockedAsync(account))
        {
            accounts.SpendPasswordHashTime(password.Length > 128 ? "" : password);
            return new SignInDenied();
        }

        // Reihenfolge ist sicherheitsrelevant: erst das Passwort, dann der Kontostatus.
        if (!await credentials.CheckPasswordAsync(account, password))
        {
            if (await credentials.RegisterFailureAsync(account))
                await outbox.QueueAsync(new(AccountMailKind.LockedOut, account.Email, account.Language.Code, null));
            return new SignInDenied();
        }

        if (!account.Confirmed) return new SignInUnconfirmed();

        await credentials.ResetFailuresAsync(account);
        return new SignInAllowed(account.Id);
    }
}

public static class RequestPasswordResetHandler
{
    public static async Task Handle(RequestPasswordReset command, IAccountDirectory accounts,
        ICredentialService credentials, IMailOutbox outbox, PublicUrl url)
    {
        if (!EmailAddress.TryCreate(command.Email, out var email)
            || await accounts.FindByEmailAsync(email) is not { Confirmed: true } account)
            return;
        var token = await credentials.CreatePasswordResetTokenAsync(account);
        var link = new Uri(url.Value,
            $"/reset-password?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}");
        await outbox.QueueAsync(new(AccountMailKind.PasswordReset, account.Email, account.Language.Code, link.AbsoluteUri));
    }
}

public static class ResetPasswordHandler
{
    public static async Task<PasswordResetOutcome> Handle(
        ResetPassword command, ICredentialService credentials, IMailOutbox outbox)
    {
        if (string.IsNullOrEmpty(command.AccountId) || string.IsNullOrEmpty(command.Token))
            return new(PasswordResetStatus.InvalidLink, null, []);
        var outcome = await credentials.ResetPasswordAsync(command.AccountId, command.Token, command.Password ?? "");
        if (outcome is { Status: PasswordResetStatus.Succeeded, Account: { } account })
            await outbox.QueueAsync(new(AccountMailKind.PasswordChanged, account.Email, account.Language.Code, null));
        return outcome;
    }
}
```
`MailTexts` erhält (DE / EN, Betreff — Text):
| Kind | DE | EN |
|---|---|---|
| LockedOut | „Dein Konto ist vorübergehend gesperrt“ — „Nach mehreren Fehlversuchen ist die Anmeldung mit Passwort 15 Minuten gesperrt. Warst du das nicht, setze dein Passwort zurück.“ | “Your account is temporarily locked” — “After several failed attempts, password sign-in is locked for 15 minutes. If this was not you, reset your password.” |
| PasswordReset | „Passwort zurücksetzen“ — „Über diesen Link vergibst du ein neues Passwort. Er ist 1 Stunde gültig und nur einmal verwendbar:“ + Link; „Hast du das nicht angefordert, ignoriere diese Nachricht.“ | “Reset your password” — “Use this link to set a new password. It is valid for 1 hour and works only once:” + link; “If you did not request this, ignore this message.” |
| PasswordChanged | „Dein Passwort wurde geändert“ — „Dein Passwort wurde geändert. Prüfe nach der Anmeldung deine Passkeys. Warst du das nicht, setze dein Passwort erneut zurück.“ | “Your password was changed” — “Your password was changed. After signing in, check your passkeys. If this was not you, reset your password again.” |
- [x] **Step 5:** grün. **Commit** `feat(application): add sign-in and password recovery use cases`

### Task 2: Identity-Implementierung

**Files:** Create `CredentialService.cs`, `SessionService.cs`, `PasswordResetTokenProvider.cs`; Modify `DependencyInjection.cs`; Test `Tests/Infrastructure.Tests/SessionSettingsTests.cs`

**Interfaces:** Consumes Task 1. Produces `AddAccountSessions(this IServiceCollection, IConfiguration)`.

- [x] **Step 1: Failing Tests** (nur Konfiguration, ohne Datenbank): `IdentityOptions.Lockout` hat `MaxFailedAccessAttempts == 5`, `DefaultLockoutTimeSpan == 15 min`, `AllowedForNewUsers`; `CookieAuthenticationOptions` (benannt `IdentityConstants.ApplicationScheme`): `Cookie.Name == "__Host-session"`, `HttpOnly`, `SecurePolicy == Always`, `SameSite == Strict`, `Cookie.Path == "/"`, `ExpireTimeSpan == 8 h`, `SlidingExpiration`; `SecurityStampValidatorOptions.ValidationInterval == 1 min`; `PasswordResetTokenOptions.TokenLifespan == 1 h`; abgelaufenes Reset-Token (Lebensdauer 1 s, 2 s warten) wird abgelehnt.
- [x] **Step 2:** rot sehen, implementieren.
`PasswordResetTokenOptions`/`PasswordResetTokenProvider` analog zum Bestätigungs-Provider (`Name = "PasswordReset"`, 1 h); `options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.Name`; `AddTokenProvider`. In `AddAccountIdentity`: `Lockout`-Werte wie oben.
```csharp
public static IServiceCollection AddAccountSessions(this IServiceCollection services, IConfiguration configuration)
{
    services.AddHttpContextAccessor();
    services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
    services.ConfigureApplicationCookie(options =>
    {
        options.Cookie.Name = "__Host-session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        // API statt Webseiten: keine Weiterleitungen.
        options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    });
    services.Configure<SecurityStampValidatorOptions>(options =>
        options.ValidationInterval = configuration.GetValue("Auth:SecurityStampInterval", TimeSpan.FromMinutes(1)));
    return services;
}
```
`ConfigureApplicationCookie` überschreibt Events: `OnValidatePrincipal` (Security Stamp) darf dabei **nicht** verloren gehen — nur die beiden Redirect-Events einzeln zuweisen, nie `options.Events = new()`.
`AddAccountIdentity()` ergänzt `.AddSignInManager()`.
`CredentialService(UserManager<ApplicationUser>)`:
- `IsLockedAsync` → `users.IsLockedOutAsync`.
- `CheckPasswordAsync` → `users.CheckPasswordAsync`.
- `RegisterFailureAsync`: bis zu 3 Versuche; je Versuch Konto neu laden (`AppDbContext.Entry(user).ReloadAsync`), `AccessFailedAsync`; bei `ConcurrencyFailure` wiederholen, damit parallele Fehlversuche mitzählen; schlägt es dauerhaft fehl → `InvalidOperationException`. Ergebnis: `await users.IsLockedOutAsync(user)` nach erfolgreichem Zählen.
- `ResetFailuresAsync` → `ResetAccessFailedCountAsync`.
- `CreatePasswordResetTokenAsync` → `GeneratePasswordResetTokenAsync`, Base64Url wie bei der Bestätigung.
- `ResetPasswordAsync`: Konto fehlt, unbestätigt oder Token nicht dekodierbar → `InvalidLink`; **zuerst** `VerifyUserTokenAsync(user, PasswordResetTokenProvider.Name, UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token)`; falsch → `InvalidLink`; Passwortprüfung wie `AccountDirectory.ValidatePasswordAsync` (gemeinsame `internal static` Methode `PasswordRules.ValidateAsync`); Fehler → `InvalidPassword` (Token bleibt gültig); dann `ResetPasswordAsync`; Erfolg → `SetLockoutEndDateAsync(user, null)`, `ResetAccessFailedCountAsync`.
`SessionService(SignInManager<ApplicationUser>, UserManager<ApplicationUser>)`: `StartAsync` lädt das Konto und ruft `SignInAsync(user, isPersistent: false)`; `EndAsync` → `SignOutAsync`.
- [x] **Step 3:** grün. **Commit** `feat(infrastructure): add sessions, lockout and password reset`

### Task 3: API und Akzeptanz-Scenarios

**Files:** Create `SessionEndpoints.cs`, `RecoveryEndpoints.cs`, `Tests/Specs/Features/{Anmeldung,Sitzung,Wiederherstellung}.feature`, `Tests/Specs/Steps/SessionSteps.cs`; Modify `Program.cs`, `AppHost/Program.cs`, `Tests/Specs/Support/{ApiClient,AppUnderTest}.cs`, `Tests/Api.Tests/SecureByDefaultTests.cs`

**Interfaces (Produces):**
| Endpoint | Zugriff | Antworten |
|---|---|---|
| `POST /api/auth/login` `{email,password}` | anonym, Rate Limit | 204; 401 `{code:"credentials.invalid"}`; 403 `{code:"account.unconfirmed"}` |
| `POST /api/auth/logout` | angemeldet | 204 |
| `GET /api/auth/me` | angemeldet | 200 `{email}`; 401 |
| `POST /api/auth/forgot-password` `{email}` | anonym, Rate Limit | immer 202 |
| `POST /api/auth/reset-password` `{accountId,token,password}` | anonym, Rate Limit | 204; 400 `ValidationProblem` mit `errors` (`token.invalid` oder Passwortcodes) |

- [x] **Step 1: Failing Scenarios** (Titel wörtlich aus der Spec; Scenario „Anfrage ohne Schutz gegen Fälschung“ und „Zu viele Anfragen“ sind bereits durch `RequestProtectionTests` abgedeckt):
```gherkin
Feature: Anmeldung mit Passwort

  Scenario: Erfolgreiche Anmeldung
    Given ein bestätigtes Konto
    When der Inhaber sich mit richtigem Passwort anmeldet
    Then beginnt eine Sitzung

  Scenario: Falsche Zugangsdaten
    Given ein bestätigtes Konto
    When jemand sich mit unbekannter Adresse oder falschem Passwort anmeldet
    Then beginnt keine Sitzung
    And die Fehlermeldung ist in beiden Fällen gleich

  Scenario: Unbestätigtes Konto
    Given ein unbestätigtes Konto
    When der Inhaber sich mit richtigem Passwort anmeldet
    Then beginnt keine Sitzung
    And er wird auf die ausstehende Bestätigung hingewiesen

  Scenario: Sperre nach Fehlversuchen
    Given 5 Fehlversuche in Folge für ein Konto
    When innerhalb von 15 Minuten das richtige Passwort eingegeben wird
    Then beginnt keine Sitzung
    And der Inhaber wird per Nachricht über die Sperre informiert
```
```gherkin
Feature: Sitzung und geschützte Bereiche

  Scenario: Zugriff ohne Sitzung
    Given keine Sitzung
    When ein Besucher die Profildaten abruft
    Then werden keine Kontodaten ausgeliefert

  Scenario: Abmelden
    Given eine gültige Sitzung
    When der Inhaber sich abmeldet
    Then sind geschützte Inhalte nicht mehr erreichbar
```
```gherkin
Feature: Passwort-Wiederherstellung

  Scenario: Wiederherstellung anfordern
    Given ein bestätigtes Konto
    When jemand für eine unbekannte und für diese Adresse die Wiederherstellung anfordert
    Then ist die Rückmeldung gleich
    And nur das bestätigte Konto erhält einen Link

  Scenario: Passwort zurücksetzen
    Given eine gültige Sitzung und ein gültiger Wiederherstellungslink
    When der Inhaber ein gültiges neues Passwort setzt
    Then gilt nur noch das neue Passwort
    And bestehende Sitzungen enden
    And der Inhaber wird benachrichtigt

  Scenario: Link abgelaufen oder bereits verwendet
    Given ein bereits verwendeter Wiederherstellungslink
    When der Link erneut benutzt wird
    Then bleibt das Passwort unverändert
```
`ApiClient` erhält `GetAsync(path)`. Gemeinsame Helfer `AccountFixture.CreateConfirmedAsync(api, address)` (registrieren, Mail lesen, bestätigen) in `Support/`. „Kein Konto verraten“: Statuscode und Body beider Antworten vergleichen. Die Sitzung wird immer über `GET /api/auth/me` beobachtet. `AppUnderTest` übergibt zusätzlich `--Auth:SecurityStampInterval=00:00:02`; der AppHost reicht den Wert wie das Rate Limit an die API durch. „Bestehende Sitzungen enden“: nach 4 s liefert `me` 401. Die 1-Minuten-Vorgabe selbst prüft der Konfigurationstest aus Task 2. Der Ablauf des Links (1 h) ist ebenfalls dort getestet.
- [x] **Step 2:** rot sehen.
- [x] **Step 3:** In `Program.cs` das Platzhalter-Cookie-Schema entfernen, `builder.Services.AddAccountSessions(builder.Configuration)` verwenden, `ICredentialService`/`ISessionService` in `AddInfrastructure` registrieren; für Wolverine bei Bedarf `AlwaysUseServiceLocationFor<ICredentialService>()` ergänzen (gleiche Begründung wie `IAccountDirectory`). `SecureByDefaultTests` ergänzen: `GET /api/auth/me` ohne Cookie → 401 und kein `Location`-Header.
```csharp
group.MapPost("/login", async (SignInWithPassword command, IMessageBus bus, ISessionService session, CancellationToken ct) =>
{
    var outcome = await bus.InvokeAsync<SignInOutcome>(command, ct);
    switch (outcome)
    {
        case SignInAllowed allowed:
            await session.StartAsync(allowed.AccountId); // Sitzung gehört in die Web-Schicht, nicht in den Handler
            return Results.NoContent();
        case SignInUnconfirmed:
            return Failure(StatusCodes.Status403Forbidden, "account.unconfirmed");
        case SignInDenied:
            return Failure(StatusCodes.Status401Unauthorized, "credentials.invalid");
    }
});

static IResult Failure(int status, string code) =>
    Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
```
Meldet der Compiler fehlende Rückgabepfade, den `switch` als Ausdruck mit lokaler async-Methode formulieren, ohne `_`-Zweig. `Results.Problem` enthält eine `traceId`; der Vergleich „gleiche Fehlermeldung“ prüft deshalb `status`, `title` und `code`.
`me`: `(ClaimsPrincipal user) => Results.Ok(new { email = user.Identity!.Name })`. `logout`: `session.EndAsync()`. `forgot-password`: `bus.PublishAsync` (Antwortzeit unabhängig vom Konto), 202. `reset-password`: `InvokeAsync<PasswordResetOutcome>`; `Succeeded` → 204, `InvalidLink` → `errors: ["token.invalid"]`, `InvalidPassword` → Passwortcodes.
- [x] **Step 4:** `dotnet test --solution App.slnx` grün; API-Logs auf Passwörter/Tokens prüfen. **Commit** `feat(auth): add password sign-in, sessions and recovery`

### Task 4: Sitzung, Guard und Anmeldeseite in Angular

**Files:** Create `core/{session.service,auth.guard,return-url}.ts`, `features/session/{login,profile}.page.{ts,html}`; Modify `app.ts`, `app.html`, `app.routes.ts`, `i18n/*.json`, `features/registration/error-keys.ts` → nach `core/error-keys.ts` verschieben; Test `Tests/web/{session.service,auth.guard,return-url,login.page,app}.spec.ts`

**Interfaces (Produces):**
```ts
export type SessionState = { email: string } | null | undefined; // undefined = noch unbekannt
class SessionService {
  readonly session: Signal<SessionState>;
  load(): Observable<SessionState>;           // GET /api/auth/me, 401 -> null; Netzwerkfehler -> null
  signIn(email: string, password: string): Observable<void>; // POST, danach load()
  signOut(): Observable<void>;                // POST, danach session = null
  clear(): void;
}
export function safeReturnUrl(value: string | null): string; // nur interne Pfade, sonst '/profile'
export const authGuard: CanActivateFn;       // ohne Sitzung: /login?returnUrl=<state.url>
```
- [x] **Step 1: Failing Tests.** `safeReturnUrl`: `'/profile'`, `'/a?b=1'` bleiben; `null`, `''`, `'https://evil.test'`, `'//evil.test'`, `'/\\evil.test'`, `'javascript:alert(1)'`, `'profile'`, `'/login'` → `'/profile'`. Guard: mit Sitzung `true`; ohne → `UrlTree` `/login?returnUrl=%2Fprofile`. `SessionService`: 401 → `null`; `signIn` holt vor dem POST das Antiforgery-Token und lädt danach `me`. Login-Seite: `autocomplete="username"` und `"current-password"`; leere Felder senden nichts; 401 zeigt „E-Mail oder Passwort ist falsch, oder die Anmeldung ist vorübergehend gesperrt.“; 403 zeigt den Hinweis zur ausstehenden Bestätigung mit Button „erneut senden“; 429/500 wie bei der Registrierung; Passwortfeld wird nach Fehler geleert; Erfolg navigiert zu `safeReturnUrl`. App-Shell: anonym Links „Anmelden“ und „Registrieren“; angemeldet „Profil“ und Button „Abmelden“; solange der Zustand unbekannt ist, keines von beiden.
- [x] **Step 2:** rot, implementieren. Profil-Platzhalter zeigt `h1` „Profil“ und die E-Mail-Adresse. Ein HTTP-Interceptor `sessionExpiredInterceptor` behandelt 401 **zentral** für alle Aufrufe außer `/api/auth/me` und `/api/auth/login`: `clear()` und Navigation zu `/login?returnUrl=…`; Test dafür.
- [x] **Step 3:** `npm run test:web`, `npm run build:web` grün. **Commit** `feat(web): add sign-in, sign-out and protected profile page`

### Task 5: Seiten zur Wiederherstellung

**Files:** Create `features/recovery/{forgot-password,reset-password}.page.{ts,html}`, `core/auth-api.ts` (gemeinsamer `post` mit Antiforgery, von `RegistrationApiService` mitbenutzt); Modify Routen, `login.page.html` (Link „Passwort vergessen?“), `i18n/*.json`; Test `Tests/web/{forgot-password,reset-password}.page.spec.ts`

- [x] **Step 1: Failing Tests.** Anfordern: ungültige Adresse sendet nichts; nach 202 immer derselbe Hinweis „Falls ein bestätigtes Konto besteht, wurde ein Link gesendet.“. Zurücksetzen: Token wird aus der Adresszeile entfernt; Passwort < 12 sendet nichts; `autocomplete="new-password"`; 204 → Erfolg mit Link zur Anmeldung; `token.invalid` → Meldung mit Link zu „Passwort vergessen“; `password.invalid` → Meldung, Formular bleibt; Button während der Anfrage gesperrt; Fokus auf Überschrift nach Erfolg.
- [x] **Step 2:** rot, implementieren. `token.invalid` in `error-keys.ts` und beiden Sprachdateien ergänzen.
- [x] **Step 3:** grün. **Commit** `feat(web): add password recovery pages`

### Task 6: Verifikation und Doku
- [x] **Step 1:** Build ohne Cache, alle .NET- und Web-Tests, `npm audit`, NuGet-Schwachstellenprüfung.
- [x] **Step 2: Manuell** mit `aspire run`: `/profile` ohne Sitzung → Anmeldung → zurück zum Profil; Abmelden; Cookie-Attribute prüfen (`__Host-session` nicht per `document.cookie` lesbar); 5 Fehlversuche → Sperrmail; Wiederherstellung über Mailpit; Konsole und API-Log prüfen.
- [x] **Step 3:** README-Stand, Spec-Tasks 5 und 6 abhaken, ADR 0001 um die Konsequenz ergänzen: „Abmelden löscht das Cookie im Browser; eine zuvor kopierte Sitzung bleibt bis zum Ablauf gültig. Sofortiges Beenden aller Sitzungen geschieht nur über den Security Stamp.“ Abweichungen im Plan notieren. **Commit** `docs: record stage 3 results`

## Bewusst nicht in diesem Plan
Zweiter Faktor (Plan 4; die Sperre zählt dann auch dessen Fehlversuche), Sprache/Theme aus dem Konto übernehmen und Passwort ändern (Plan 4), Anmeldemethode und -zeit in der Sitzung (ab Plan 4 benötigt), administrative Sperre (Plan 6).

## Bekannte Restrisiken
- Wer eine Adresse kennt, kann das Konto durch Fehlversuche für die Passwort-Anmeldung sperren (Spec-Verhalten; Passkeys bleiben ab Plan 5 nutzbar).
- „Wiederherstellung anfordern“ lässt sich für Mail-Belästigung nutzen; begrenzt nur durch das Rate Limit.
- Die Anmeldung gleicht Antwortzeiten nur näherungsweise an (Hash-Aufwand, nicht Datenbankzugriffe).

---

## Abweichungen und Ergebnisse der Ausführung (2026-11-25)
- **Fehler aus Plan 2 behoben:** Der Token-Abruf zählte gegen das Rate Limit der Anmeldefunktionen. Beim manuellen Test bekam eine Anmeldung 429. Er hat jetzt ein eigenes Limit (Faktor 5), mit Tests.
- **Parallele Fehlversuche:** bis zu 10 statt 3 Wiederholungen bei `ConcurrencyFailure`. Das Verhalten unter Parallelität ist **nicht** automatisiert getestet.
- **`safeReturnUrl`:** lehnt zusätzlich Steuerzeichen und Backslashes ab.
- **`AuthApi`** schon in Task 4 angelegt (wird von `SessionService` benötigt).
- **Zusätzlicher Test:** Nur `logout` und `me` verlangen eine Sitzung; alle anderen Endpoints sind ausdrücklich anonym.

## Security-Review nach Stufe 3 (2026-11-25)
Drei nachgestellte Fehler, alle behoben:
1. **Sperre parallel umgehbar** (18 Passwörter geprüft): Zeilensperre je Konto (`ExclusiveAsync`, `PasswordGate`); Scenario „Gleichzeitige Fehlversuche“ gegen die echte Datenbank.
2. **Konto-Übernahme durch Vorab-Registrierung:** Bestätigung verlangt Link und Passwort; Wiederherstellung auch für unbestätigte Konten. Spec geändert.
3. **500 bei gültigen Adressen mit Sonderzeichen:** `AllowedUserNameCharacters = ""`.

Offen aus dem Review: Sicherheits-Header, ForwardedHeaders hinter Proxys, Data-Protection-Schlüssel, Grenzen für konfigurierbare Sicherheitswerte (vor Produktivbetrieb).
