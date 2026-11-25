# Oberflächengerüst, Registrierung und E-Mail-Bestätigung (Plan 2 von 7) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Besucher wechseln Sprache und Theme, registrieren ein Konto und bestätigen es über eine Nachricht, die in Mailpit ankommt.

**Architecture:** Vertical Slices unter `Application/Features`, Wolverine als Mediator und für den asynchronen Mailversand. ASP.NET Core Identity liegt hinter `IAccountDirectory` in der Infrastructure. Die Angular-App erhält eine Shell mit `PreferencesService` und zwei Seitenabläufe.

**Tech Stack:** wie Plan 1, zusätzlich WolverineFx 6.65.1, ASP.NET Core Identity 11.0.0, Npgsql EF Core 11.0.0, MailKit 5.0.0, Transloco 8.4.0

**Spec:** `UserStories/account-authentication.openspec.md` — Requirements „Registrierung“, „E-Mail-Bestätigung“, „Sprachumschaltung“ und „Theme-Umschaltung“ (Besucheranteil), „Anfrage ohne Schutz gegen Fälschung“, „Zu viele Anfragen“; Spec-Tasks 3, 4 und der Antiforgery-/Rate-Limit-Teil von 5.

## Global Constraints
- Branch `feature/account-authentication`, Conventional Commits.
- `net11.0`, Warnungen sind Fehler, Versionen nur in `Directory.Packages.props`.
- Domain ohne Pakete und Referenzen; Identity nur in Infrastructure.
- Passwort: mindestens 12 Zeichen, keine Zusammensetzungsregeln. Bestätigungslink: 24 h.
- Registrierung und erneutes Senden antworten unabhängig davon, ob ein Konto existiert.
- 20 Anfragen pro Minute und Quelle auf anonymen Auth-Endpoints (`RateLimit:PermitLimit`).
- Links in Nachrichten nur aus `App:PublicUrl`, nie aus dem Host-Header.
- Keine Tokens, Passwörter oder Links im Log.
- Alle sichtbaren Texte in DE und EN. Kein `localStorage` außer `lang` und `theme`.
- Bootstrap-6-Markup laut Skill `frontend-agent`.

## Vorab geprüft
- **Identity-Token folgt nicht dem registrierten `TimeProvider`:** Eine Probe mit .NET 11 hat ein 24-h-Token nach +25 h (Fake-Uhr) akzeptiert. Folge: Ablauf-Test mit `TokenLifespan` von 1 s und echter Wartezeit; die 24 h prüft ein eigener Test am Options-Wert.
- WolverineFx 6 braucht im Modus `Dynamic` das Paket `WolverineFx.RuntimeCompilation`.
- `dotnet-ef` 11.0.0 ist installiert.

## Bei der Ausführung zu verifizieren (nicht durch Doku belegt)
- Mailpit-API: angenommen `GET /api/v1/messages` (`messages[].ID`, `.To[].Address`, `.Subject`) und `GET /api/v1/message/{ID}` (`Text`). Gegen die Swagger-Oberfläche des laufenden Mailpit prüfen.
- Transloco: `TranslocoService.setActiveLang` und `TranslocoDirective` (`*transloco="let t"`) durch Build und Tests belegen.
- MailKit 5.0.0 ist ein neues Major: API durch Build belegen.

## Voraussetzungen (Freigabe durch den User nötig)
| Download | Quelle |
|---|---|
| NuGet: WolverineFx und WolverineFx.RuntimeCompilation 6.65.1, MailKit 5.0.0, Microsoft.AspNetCore.Identity.EntityFrameworkCore 11.0.0, Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0, Microsoft.EntityFrameworkCore.Design 11.0.0, samt Abhängigkeiten, soweit nicht im Cache | nuget.org |
| npm: `@jsverse/transloco` 8.4.0 samt Abhängigkeiten (0,6 MB ohne Abhängigkeiten) | npmjs.org |

Außerdem: Das Datenbank-Volume `app-postgres-data` wird in Docker angelegt.

## Dateistruktur
```
src/Domain/Accounts/{EmailAddress,Language,Theme}.cs
src/Application/Abstractions/{IAccountDirectory,IMailSender,PublicUrl}.cs
src/Application/Features/Registration/{RegisterAccount,ConfirmEmail,ResendConfirmation}.cs
src/Application/Features/Mail/{AccountMail,AccountMailHandler,MailTexts}.cs
src/Infrastructure/Identity/{ApplicationUser,AppDbContext,AccountDirectory,ConfirmationTokenProvider}.cs
src/Infrastructure/Mail/SmtpMailSender.cs
src/Infrastructure/DependencyInjection.cs
src/Infrastructure/Migrations/
src/Api/Security/{AntiforgeryProtection,AuthRateLimit}.cs
src/Api/Endpoints/RegistrationEndpoints.cs
src/web/src/app/core/{preferences.service,transloco-loader}.ts
src/web/src/app/shell/{language-switcher,theme-switcher}.component.ts
src/web/src/app/features/registration/{registration-api.service,register.page,confirm-email.page}.ts
src/web/public/{theme-init.js,i18n/de.json,i18n/en.json}
Tests/{Domain.Tests,Application.Tests,Infrastructure.Tests}/
```

---

### Task 1: Antiforgery und Rate Limiting

**Files:** Create `src/Api/Security/AntiforgeryProtection.cs`, `src/Api/Security/AuthRateLimit.cs`; Modify `src/Api/Program.cs`; Test `Tests/Api.Tests/RequestProtectionTests.cs`

**Interfaces:** Produces `GET /api/auth/antiforgery` (204, setzt Cookie `XSRF-TOKEN`), Header `X-XSRF-TOKEN`, Policy-Name `AuthRateLimit.Policy = "auth"`.

- [x] **Step 1: Failing Tests**
```csharp
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class RequestProtectionTests
{
    [Test]
    public async Task Post_WithoutAntiforgeryToken_IsRejected()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var response = await client.PostAsync("/api/auth/anything", null);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task AnonymousAuthRequests_AboveLimit_AreRejected()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseSetting("RateLimit:PermitLimit", "2"));
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        await client.GetAsync("/api/auth/antiforgery");
        await client.GetAsync("/api/auth/antiforgery");
        var third = await client.GetAsync("/api/auth/antiforgery");

        await Assert.That(third.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
    }
}
```
- [x] **Step 2:** `dotnet test --project Tests/Api.Tests` → 2 neue Tests FAIL.
- [x] **Step 3: Implementierung**
```csharp
using Microsoft.AspNetCore.Antiforgery;

namespace App.Api.Security;

public static class AntiforgeryProtection
{
    public static IServiceCollection AddSpaAntiforgery(this IServiceCollection services) =>
        services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-XSRF-TOKEN";
            o.Cookie.Name = "__Host-antiforgery";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
        });

    // Gilt für alle zustandsändernden Requests unter /api, unabhängig vom Endpoint.
    public static IApplicationBuilder UseApiAntiforgery(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var safe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            if (!safe && context.Request.Path.StartsWithSegments("/api")
                && !await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            await next(context);
        });

    public static void MapAntiforgeryToken(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/auth/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!,
                new CookieOptions { HttpOnly = false, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting(AuthRateLimit.Policy);
}
```
```csharp
using System.Threading.RateLimiting;

namespace App.Api.Security;

public static class AuthRateLimit
{
    public const string Policy = "auth";

    public static IServiceCollection AddAuthRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(Policy, context =>
            {
                var limit = context.RequestServices.GetRequiredService<IConfiguration>()
                    .GetValue("RateLimit:PermitLimit", 20);
                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
            });
        });
}
```
In `Program.cs`: `AddSpaAntiforgery()`, `AddAuthRateLimit()`; Reihenfolge `UseRateLimiter()` nach `UseAuthentication()`, dann `UseApiAntiforgery()`, dann `UseAuthorization()`; `app.MapAntiforgeryToken()`. Kommentar an der Rate-Limit-Klasse: Hinter dem Dev-Proxy ist die Quelle immer localhost; produktiv sind `ForwardedHeaders` mit `KnownProxies` nötig.
- [x] **Step 4:** Tests → 4 bestanden. **Commit** `feat(api): add antiforgery and auth rate limiting`

### Task 2: Domain

**Files:** Create `src/Domain/Accounts/{EmailAddress,Language,Theme}.cs`, `Tests/Domain.Tests/{Domain.Tests.csproj,AccountValueTests.cs}` (in `App.slnx`)

**Interfaces:** Produces `EmailAddress.TryCreate(string?, out EmailAddress)`, `EmailAddress.Value`; `Language.From(string?)` mit `Language.German`/`.English`, `.Code`; `enum Theme { System, Light, Dark }`.

- [x] **Step 1: Failing Tests**
```csharp
using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AccountValueTests
{
    [Test]
    [Arguments("  Maria@Example.test ", "Maria@Example.test")]
    public async Task ValidAddress_IsTrimmed(string input, string expected)
    {
        await Assert.That(EmailAddress.TryCreate(input, out var email)).IsTrue();
        await Assert.That(email.Value).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("ohne-at")]
    [Arguments("a@")]
    [Arguments("a b@example.test")]
    [Arguments("Name <a@example.test>")]
    [Arguments("a@example.test\r\nBcc: x@example.test")]
    public async Task InvalidAddress_IsRejected(string? input) =>
        await Assert.That(EmailAddress.TryCreate(input, out _)).IsFalse();

    [Test]
    [Arguments("en", "en")]
    [Arguments("EN-us", "en")]
    [Arguments("de", "de")]
    [Arguments("fr", "de")]
    [Arguments(null, "de")]
    public async Task Language_FallsBackToGerman(string? input, string expected) =>
        await Assert.That(Language.From(input).Code).IsEqualTo(expected);
}
```
- [x] **Step 2:** `dotnet test --project Tests/Domain.Tests` → Build-FAIL.
- [x] **Step 3: Implementierung**
```csharp
using System.Net.Mail;

namespace App.Domain.Accounts;

public readonly record struct EmailAddress
{
    public string Value { get; }
    private EmailAddress(string value) => Value = value;

    public static bool TryCreate(string? input, out EmailAddress email)
    {
        email = default;
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 254 || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || !MailAddress.TryCreate(text, out var parsed) || parsed.Address != text)
            return false;
        email = new EmailAddress(text);
        return true;
    }
}
```
```csharp
namespace App.Domain.Accounts;

public sealed record Language
{
    public static readonly Language German = new("de");
    public static readonly Language English = new("en");
    public string Code { get; }
    private Language(string code) => Code = code;

    public static Language From(string? code) =>
        code?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true ? English : German;
}
```
```csharp
namespace App.Domain.Accounts;

public enum Theme { System, Light, Dark }
```
- [x] **Step 4:** Tests bestanden. **Commit** `feat(domain): add account value objects`

### Task 3: Application-Use-Cases

**Files:** Create alle Dateien unter `src/Application/{Abstractions,Features}` und `Tests/Application.Tests/{Application.Tests.csproj,Fakes.cs,RegistrationTests.cs}`

**Interfaces (Produces):**
```csharp
// Abstractions
public record PublicUrl(Uri Value);
public record NewAccount(EmailAddress Email, string Password, Language Language, Theme Theme);
public record AccountRef(string Id, string Email, Language Language, bool Confirmed);
public interface IAccountDirectory
{
    Task<IReadOnlyList<string>> ValidatePasswordAsync(string password); // Fehlercodes
    Task<AccountRef?> FindByEmailAsync(EmailAddress email);
    Task<AccountRef?> TryCreateAsync(NewAccount account);   // null, wenn die Adresse inzwischen vergeben ist
    Task<string> CreateConfirmationTokenAsync(AccountRef account); // URL-sicher
    Task<bool> ConfirmAsync(string accountId, string token);
    void SpendPasswordHashTime(string password);              // gleicht Antwortzeiten an
}
public interface IMailSender { Task SendAsync(string to, string subject, string body, CancellationToken ct); }

// Features
public record RegisterAccount(string? Email, string? Password, string? Language, string? Theme);
public record RegistrationAccepted;
public record RegistrationRejected(IReadOnlyList<string> Errors); // "email.invalid", "password.tooShort"
public union RegisterAccountResult(RegistrationAccepted, RegistrationRejected);
public record ConfirmEmail(string? AccountId, string? Token);
public record ResendConfirmation(string? Email);
public enum AccountMailKind { Confirmation, AlreadyRegistered }
public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? Link);
```

- [x] **Step 1: Fake und failing Tests.** `Fakes.cs`: `FakeAccounts : IAccountDirectory` mit `Dictionary<string, AccountRef>` (Schlüssel: Adresse in Kleinschreibung); `ValidatePasswordAsync` liefert `["password.tooShort"]` bei Länge < 12; `CreateConfirmationTokenAsync` liefert `"tok"`; `ConfirmAsync` ist wahr bei Token `"tok"`; zählt `int HashSpent`. `int Count` liefert die Anzahl der Konten, `void MarkConfirmed(string email)` setzt `Confirmed = true`; `TryCreateAsync` verwendet die Adresse als `Id` und legt das Konto unbestätigt an. `RecordingOutbox : IMailOutbox` sammelt `List<AccountMail> Sent`.

Zusätzliche Abstraktion in `Abstractions/IMailSender.cs`, damit Handler ohne Wolverine testbar sind:
```csharp
public interface IMailOutbox { Task QueueAsync(AccountMail mail); }
```
`RegistrationTests.cs`:
```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class RegistrationTests
{
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));

    private Task<RegisterAccountResult> Register(string email, string password = "ein-langes-passwort") =>
        RegisterAccountHandler.Handle(new(email, password, "en", "Dark"), _accounts, _outbox, Url);

    [Test]
    public async Task NewAddress_CreatesAccount_AndSendsConfirmation()
    {
        var result = await Register("neu@example.test");

        await Assert.That(result is RegistrationAccepted).IsTrue();
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.Confirmation);
        await Assert.That(_outbox.Sent.Single().LanguageCode).IsEqualTo("en");
        await Assert.That(_outbox.Sent.Single().Link)
            .IsEqualTo("https://app.test/confirm-email?accountId=neu%40example.test&token=tok");
    }

    [Test]
    public async Task KnownAddress_IsAccepted_ButOnlyNotifiesOwner()
    {
        await Register("da@example.test");
        _outbox.Sent.Clear();

        var result = await Register("da@example.test");

        await Assert.That(result is RegistrationAccepted).IsTrue();
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.AlreadyRegistered);
        await Assert.That(_accounts.Count).IsEqualTo(1);
        await Assert.That(_accounts.HashSpent).IsEqualTo(1);
    }

    [Test]
    [Arguments("kaputt", "ein-langes-passwort", "email.invalid")]
    [Arguments("neu@example.test", "kurz", "password.tooShort")]
    public async Task InvalidInput_IsRejected_WithoutAccount(string email, string password, string error)
    {
        var result = await Register(email, password);

        var errors = result switch { RegistrationRejected r => r.Errors, RegistrationAccepted => [] };
        await Assert.That(errors).Contains(error);
        await Assert.That(_accounts.Count).IsEqualTo(0);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Resend_OnlySendsForUnconfirmedAccount()
    {
        await Register("offen@example.test");
        _outbox.Sent.Clear();

        await ResendConfirmationHandler.Handle(new("unbekannt@example.test"), _accounts, _outbox, Url);
        await Assert.That(_outbox.Sent).IsEmpty();

        await ResendConfirmationHandler.Handle(new("offen@example.test"), _accounts, _outbox, Url);
        await Assert.That(_outbox.Sent.Count).IsEqualTo(1);

        _accounts.MarkConfirmed("offen@example.test");
        await ResendConfirmationHandler.Handle(new("offen@example.test"), _accounts, _outbox, Url);
        await Assert.That(_outbox.Sent.Count).IsEqualTo(1);
    }
}
```
- [x] **Step 2:** Run → Build-FAIL.
- [x] **Step 3: Implementierung**
```csharp
public static class ConfirmationMail
{
    public static async Task QueueAsync(AccountRef account, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url)
    {
        var token = await accounts.CreateConfirmationTokenAsync(account);
        var link = new Uri(url.Value,
            $"/confirm-email?accountId={Uri.EscapeDataString(account.Id)}&token={Uri.EscapeDataString(token)}");
        await outbox.QueueAsync(new(AccountMailKind.Confirmation, account.Email, account.Language.Code, link.AbsoluteUri));
    }
}

public static class RegisterAccountHandler
{
    public static async Task<RegisterAccountResult> Handle(
        RegisterAccount command, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url)
    {
        var errors = new List<string>();
        if (!EmailAddress.TryCreate(command.Email, out var email)) errors.Add("email.invalid");
        var password = command.Password ?? "";
        errors.AddRange(await accounts.ValidatePasswordAsync(password));
        if (errors.Count > 0) return new RegistrationRejected(errors);

        var existing = await accounts.FindByEmailAsync(email);
        if (existing is null)
        {
            var theme = Enum.TryParse<Theme>(command.Theme, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t : Theme.System;
            var created = await accounts.TryCreateAsync(new(email, password, Language.From(command.Language), theme));
            if (created is not null)
            {
                await ConfirmationMail.QueueAsync(created, accounts, outbox, url);
                return new RegistrationAccepted();
            }
            existing = await accounts.FindByEmailAsync(email); // paralleles Anlegen
        }
        else accounts.SpendPasswordHashTime(password);

        if (existing is not null)
            await outbox.QueueAsync(new(AccountMailKind.AlreadyRegistered, existing.Email, existing.Language.Code, null));
        return new RegistrationAccepted();
    }
}

public static class ResendConfirmationHandler
{
    public static async Task Handle(ResendConfirmation command, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url)
    {
        if (EmailAddress.TryCreate(command.Email, out var email)
            && await accounts.FindByEmailAsync(email) is { Confirmed: false } account)
            await ConfirmationMail.QueueAsync(account, accounts, outbox, url);
    }
}

public static class ConfirmEmailHandler
{
    public static Task<bool> Handle(ConfirmEmail command, IAccountDirectory accounts) =>
        string.IsNullOrEmpty(command.AccountId) || string.IsNullOrEmpty(command.Token)
            ? Task.FromResult(false)
            : accounts.ConfirmAsync(command.AccountId, command.Token);
}

public static class AccountMailHandler
{
    public static Task Handle(AccountMail mail, IMailSender sender, CancellationToken ct)
    {
        var (subject, body) = MailTexts.Render(mail);
        return sender.SendAsync(mail.To, subject, body, ct);
    }
}

public static class MailTexts
{
    public static (string Subject, string Body) Render(AccountMail mail) => (mail.Kind, mail.LanguageCode) switch
    {
        (AccountMailKind.Confirmation, "en") => ("Confirm your account",
            $"Please confirm your account. The link is valid for 24 hours:\n\n{mail.Link}\n"),
        (AccountMailKind.Confirmation, _) => ("Bitte bestätige dein Konto",
            $"Bitte bestätige dein Konto. Der Link ist 24 Stunden gültig:\n\n{mail.Link}\n"),
        (AccountMailKind.AlreadyRegistered, "en") => ("Sign-up attempt with your address",
            "Someone tried to sign up with your address. You already have an account. Nothing was changed."),
        (AccountMailKind.AlreadyRegistered, _) => ("Registrierungsversuch mit deiner Adresse",
            "Jemand hat versucht, sich mit deiner Adresse zu registrieren. Du hast bereits ein Konto. Es wurde nichts geändert."),
        _ => throw new ArgumentOutOfRangeException(nameof(mail)),
    };
}
```
Der Fake nutzt die Adresse als `Id`, deshalb enthält der erwartete Link `neu%40example.test`. Jede Klasse in die in „Dateistruktur“ genannte Datei; `Application.csproj` referenziert nur `Domain`.
- [x] **Step 4:** Tests bestanden. **Commit** `feat(application): add registration and confirmation use cases`

### Task 4: Persistenz, Identity, Mailversand, Endpoints

**Files:** Create `src/Infrastructure/**`, `src/Api/Endpoints/RegistrationEndpoints.cs`, `Tests/Infrastructure.Tests/`, `Tests/Specs/{Features/Registrierung.feature,Features/EmailBestaetigung.feature,Steps/RegistrationSteps.cs,Support/AppUnderTest.cs,Support/Mailbox.cs,Support/ApiClient.cs}`; Modify `src/Api/Program.cs`, `src/AppHost/Program.cs`, `Tests/Specs/Steps/OrchestrationSteps.cs`, `Directory.Packages.props`

**Interfaces:** Consumes `IAccountDirectory`, `IMailSender`, `IMailOutbox`, `PublicUrl`. Produces `POST /api/auth/register` (202 | 400 `ValidationProblem`, Schlüssel `errors`), `POST /api/auth/confirm-email` (204 | 400), `POST /api/auth/resend-confirmation` (202).

- [x] **Step 1: Gemeinsame Test-Anwendung.** `AppUnderTest` (Reqnroll `[BeforeTestRun]`/`[AfterTestRun]`, statische Instanz ist hier die einzige erlaubte, da pro Lauf genau ein AppHost wegen Port 4200 möglich ist) startet den AppHost mit den Argumenten `--Persistence:UseVolume=false`, `--RateLimit:PermitLimit=1000` und wartet auf `web` und `api`. `OrchestrationSteps` verwendet diese Instanz. `ApiClient` ruft über `https://localhost:4200` zuerst `/api/auth/antiforgery` auf, hält Cookies in einem `CookieContainer` und setzt `X-XSRF-TOKEN` aus dem Cookie `XSRF-TOKEN`. `Mailbox` liest Mailpit über den Endpoint `ui` und wartet bis zu 15 s auf eine Nachricht an eine Adresse. Jede Szenario-Adresse enthält eine GUID.
- [x] **Step 2: Failing Scenarios** — Titel wörtlich aus der Spec.
```gherkin
Feature: Registrierung

  Scenario: Neues Konto registrieren
    Given zur Adresse existiert kein Konto
    When ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert
    Then wird die Registrierung angenommen
    And eine Nachricht "Bitte bestätige dein Konto" kommt an

  Scenario: Adresse ist bereits registriert
    Given zur Adresse existiert ein Konto
    When ein Besucher sich erneut mit dieser Adresse registriert
    Then wird die Registrierung angenommen
    And eine Nachricht "Registrierungsversuch mit deiner Adresse" kommt an

  Scenario: Passwort ist zu kurz
    When ein Besucher sich mit einem Passwort unter 12 Zeichen registriert
    Then wird die Registrierung wegen "password.tooShort" abgelehnt
    And an die Adresse geht keine Nachricht

  Scenario: E-Mail-Adresse ist ungültig
    When ein Besucher sich mit einer ungültigen Adresse registriert
    Then wird die Registrierung wegen "email.invalid" abgelehnt
```
```gherkin
Feature: E-Mail-Bestätigung

  Scenario: Konto bestätigen
    Given ein unbestätigtes Konto mit gültigem Bestätigungslink
    When der Inhaber den Link öffnet
    Then ist das Konto bestätigt

  Scenario: Bestätigungslink ist abgelaufen oder verändert
    Given ein ungültiger Bestätigungslink
    When der Link geöffnet wird
    Then bleibt das Konto unbestätigt

  Scenario: Bestätigungsnachricht erneut anfordern
    When jemand für eine unbekannte Adresse eine neue Bestätigungsnachricht anfordert
    Then lautet die Rückmeldung wie bei einem unbestätigten Konto
    And an die unbekannte Adresse geht keine Nachricht
```
Nachweise: „unbestätigt“ wird beobachtbar geprüft, indem `resend-confirmation` weiterhin eine Nachricht erzeugt; „bestätigt“, indem es keine mehr erzeugt. „Keine Nachricht“ = 3 s nach einer nachfolgend eingetroffenen Kontrollnachricht liegt für die Adresse nichts vor. „Öffnet den Link“ = `accountId` und `token` aus dem Link an `confirm-email` senden. Die Step Definitions binden genau diese Sätze.
- [x] **Step 3:** `dotnet test --project Tests/Specs` → neue Scenarios FAIL (404 bzw. 401).
- [x] **Step 4: Infrastructure-Test** `Tests/Infrastructure.Tests/ConfirmationTokenTests.cs`: baut `ServiceCollection` mit `AddAccountIdentity()` und einem In-Test-`IUserStore<ApplicationUser>` (nur `GetUserIdAsync`/`GetUserNameAsync`, Rest `NotSupportedException`) sowie `EphemeralDataProtectionProvider`. Test 1: `IOptions<ConfirmationTokenOptions>.Value.TokenLifespan == TimeSpan.FromHours(24)`. Test 2: nach `Configure<ConfirmationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromSeconds(1))` und `await Task.Delay(2000)` liefert `VerifyUserTokenAsync(user, ConfirmationTokenProvider.Name, "EmailConfirmation", token)` `false`, unmittelbar nach Erzeugung `true`. Test 3: `IOptions<IdentityOptions>.Value.Password` hat `RequiredLength == 12`, `RequiredUniqueChars == 1` und alle `Require*`-Flags `false`. Zuerst rot sehen.
- [x] **Step 5: Implementierung Infrastructure**
```csharp
public sealed class ApplicationUser : IdentityUser
{
    public string Language { get; set; } = "de";
    public Theme Theme { get; set; } = Theme.System;
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options);

public sealed class ConfirmationTokenOptions : DataProtectionTokenProviderOptions
{
    public ConfirmationTokenOptions() { Name = ConfirmationTokenProvider.Name; TokenLifespan = TimeSpan.FromHours(24); }
}

public sealed class ConfirmationTokenProvider(
    IDataProtectionProvider protection, IOptions<ConfirmationTokenOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger)
{
    public const string Name = "EmailConfirmation";
}
```
`DependencyInjection.AddAccountIdentity()`:
```csharp
public static IdentityBuilder AddAccountIdentity(this IServiceCollection services)
{
    services.AddTransient<ConfirmationTokenProvider>();
    return services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedAccount = true;
        o.Password.RequiredLength = 12;
        o.Password.RequiredUniqueChars = 1;
        o.Password.RequireDigit = o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
        o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        o.Tokens.EmailConfirmationTokenProvider = ConfirmationTokenProvider.Name;
    }).AddTokenProvider<ConfirmationTokenProvider>(ConfirmationTokenProvider.Name);
}
```
`AccountDirectory(UserManager<ApplicationUser> users)`: `ValidatePasswordAsync` ruft alle `users.PasswordValidators` mit einem leeren `ApplicationUser` auf und bildet `PasswordTooShort` auf `password.tooShort` ab, andere Codes auf `password.invalid`; zusätzlich Länge > 128 → `password.invalid`. `TryCreateAsync` setzt `UserName = Email`, `CreateAsync(user, password)`; bei `DuplicateUserName`/`DuplicateEmail` oder `DbUpdateException` mit `PostgresException.SqlState == PostgresErrorCodes.UniqueViolation` → `null`, sonstige Fehler → `InvalidOperationException` mit den Fehlercodes. Token mit `WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(...))`; `ConfirmAsync` dekodiert in `try/catch (FormatException)` → `false`, unbekanntes Konto → `false`, bereits bestätigtes Konto → `false`. Damit ein Link nur einmal wirkt, nach Erfolg `UpdateSecurityStampAsync`. `SpendPasswordHashTime` ruft `users.PasswordHasher.HashPassword(new ApplicationUser(), password)`.

`SmtpMailSender(IConfiguration)`: liest `Smtp:Endpoint` (URI `tcp://host:port`) und `Smtp:From` (Standard `no-reply@app.test`), sendet mit MailKit `SmtpClient`, `SecureSocketOptions.None` **nur** wenn die Umgebung Development ist, sonst `StartTls`.

`AddInfrastructure(IHostApplicationBuilder)`: `AddDbContext<AppDbContext>(UseNpgsql(ConnectionStrings:appdb))`, `AddAccountIdentity().AddEntityFrameworkStores<AppDbContext>()`, `AddDataProtection().SetApplicationName("App")`, Registrierung von `IAccountDirectory`, `IMailSender`.
- [x] **Step 6: API**
```csharp
builder.Host.UseWolverine(o =>
{
    o.Discovery.IncludeAssembly(typeof(RegisterAccount).Assembly);
    o.Policies.OnException<System.Net.Sockets.SocketException>()
        .RetryWithCooldown(1.Seconds(), 5.Seconds(), 15.Seconds());
});
```
`IMailOutbox` in `src/Api/WolverineMailOutbox.cs`: `class WolverineMailOutbox(IMessageBus bus) : IMailOutbox { public Task QueueAsync(AccountMail mail) => bus.PublishAsync(mail).AsTask(); }`. `PublicUrl` aus `App:PublicUrl`, fehlt der Wert → Startfehler; in `WebApplicationFactory`-Tests per `UseSetting` setzen bzw. für Development in `appsettings.Development.json` auf `https://localhost:4200`. Verlangt Wolverine für Dienste Service Location, die Registrierung konkret machen statt `ServiceLocationPolicy` zu lockern.

`RegistrationEndpoints.Map`: Gruppe `/api/auth` mit `AllowAnonymous()` und `RequireRateLimiting(AuthRateLimit.Policy)`; `register` ruft `bus.InvokeAsync<RegisterAccountResult>` und bildet ohne `_`-Zweig ab: `RegistrationAccepted => Results.Accepted()`, `RegistrationRejected r => Results.ValidationProblem(new Dictionary<string, string[]> { ["errors"] = [.. r.Errors] })`; `confirm-email` → `InvokeAsync<bool>` → 204 | 400; `resend-confirmation` → `InvokeAsync` → 202. Damit Antwortzeiten nichts verraten, veröffentlicht `resend-confirmation` den Befehl mit `PublishAsync` statt ihn inline auszuführen.

Migration beim Start nur in Development: `await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();` und nur, wenn eine Connection String konfiguriert ist (API-Tests ohne DB).
- [x] **Step 7:** `dotnet ef migrations add InitialIdentity --project src/Infrastructure --startup-project src/Api`. Prüfen: Tabelle `AspNetUserPasskeys` ist enthalten, Index auf `NormalizedUserName` ist unique.
- [x] **Step 8: AppHost.** `AddPostgres("postgres")`; wenn `builder.Configuration.GetValue("Persistence:UseVolume", true)`, dann `.WithDataVolume("app-postgres-data")`. API: `.WithEnvironment("App__PublicUrl", "https://localhost:4200")`, `RateLimit__PermitLimit` aus der AppHost-Konfiguration durchreichen, falls gesetzt.
- [x] **Step 9:** `dotnet test --solution App.slnx` → alles grün. Bei Fehlern zuerst `aspire describe` und Ressourcen-Logs. **Commit** `feat(auth): add registration with email confirmation`

### Task 5: Oberflächengerüst mit Sprache und Theme

**Files:** Create `src/web/src/app/core/{preferences.service,transloco-loader}.ts`, `src/web/src/app/shell/{language-switcher,theme-switcher}.component.ts`, `src/web/public/theme-init.js`, `src/web/public/i18n/{de,en}.json`; Modify `app.ts`, `app.html`, `app.config.ts`, `index.html`; Test `Tests/web/{preferences.service,app}.spec.ts`

**Interfaces:** Produces `PreferencesService` mit `language: Signal<'de'|'en'>`, `theme: Signal<'system'|'light'|'dark'>`, `setLanguage(l)`, `setTheme(t)`.

- [x] **Step 1:** `npm install @jsverse/transloco@8.4.0 --workspace web`.
- [x] **Step 2: Failing Tests** für `PreferencesService` (Scenarios „Sprache als Besucher wechseln“, „Theme wechseln“, „Systemeinstellung folgen“): (a) ohne Speicher und mit `navigator.language = 'en-US'` ist die Sprache `en`, mit `fr-FR` `de`; (b) gespeichertes `lang=de` schlägt Browsersprache; (c) `setLanguage('en')` speichert, setzt `document.documentElement.lang` und ruft `TranslocoService.setActiveLang('en')`; (d) `setTheme('dark')` setzt `data-bs-theme="dark"` und speichert; (e) `setTheme('system')` entfernt das Attribut, damit CSS dem System folgt; (f) wirft `localStorage` beim Zugriff, funktioniert der Dienst ohne Persistenz. Vor jedem Test Speicher und Attribute zurücksetzen. Zusätzlich ein Test, dass `de.json` und `en.json` dieselben Schlüssel haben.
- [x] **Step 3:** Rot sehen, dann implementieren:
```ts
export type AppLanguage = 'de' | 'en';
export type AppTheme = 'system' | 'light' | 'dark';

@Injectable({ providedIn: 'root' })
export class PreferencesService {
  private readonly transloco = inject(TranslocoService);
  private readonly document = inject(DOCUMENT);
  private readonly _language = signal<AppLanguage>(this.initialLanguage());
  private readonly _theme = signal<AppTheme>(this.initialTheme());
  readonly language = this._language.asReadonly();
  readonly theme = this._theme.asReadonly();

  constructor() {
    this.applyLanguage(this._language());
    this.applyTheme(this._theme());
  }

  setLanguage(language: AppLanguage): void {
    this._language.set(language);
    this.write('lang', language);
    this.applyLanguage(language);
  }

  setTheme(theme: AppTheme): void {
    this._theme.set(theme);
    this.write('theme', theme);
    this.applyTheme(theme);
  }

  private applyLanguage(language: AppLanguage): void {
    this.document.documentElement.lang = language;
    this.transloco.setActiveLang(language);
  }

  private applyTheme(theme: AppTheme): void {
    const root = this.document.documentElement;
    if (theme === 'system') root.removeAttribute('data-bs-theme');
    else root.setAttribute('data-bs-theme', theme);
  }

  private initialLanguage(): AppLanguage {
    const stored = this.read('lang');
    if (stored === 'de' || stored === 'en') return stored;
    return navigator.language.toLowerCase().startsWith('en') ? 'en' : 'de';
  }

  private initialTheme(): AppTheme {
    const stored = this.read('theme');
    return stored === 'light' || stored === 'dark' ? stored : 'system';
  }

  // Speicher kann gesperrt sein (Privatmodus, Richtlinien); dann gilt die Wahl nur für die Sitzung.
  private read(key: string): string | null {
    try { return localStorage.getItem(key); } catch { return null; }
  }

  private write(key: string, value: string): void {
    try { localStorage.setItem(key, value); } catch { return; }
  }
}
```
`public/theme-init.js` (in `index.html` im `<head>` als normales Script, verhindert Aufblitzen):
```js
try {
  const theme = localStorage.getItem('theme');
  if (theme === 'light' || theme === 'dark') document.documentElement.setAttribute('data-bs-theme', theme);
} catch { /* Speicher gesperrt: System-Theme gilt */ }
```
Transloco: `provideTransloco({ config: { availableLangs: ['de','en'], defaultLang: 'de', reRenderOnLangChange: true, prodMode: !isDevMode() }, loader: TranslocoHttpLoader })`, Loader lädt `/i18n/{lang}.json`. `provideHttpClient()` (die XSRF-Unterstützung von Angular nutzt standardmäßig `XSRF-TOKEN`/`X-XSRF-TOKEN`; durch Build und E2E belegen).
Switcher: je ein `<fieldset>` mit visuell versteckter `<legend>` bzw. `<label>` + `<select class="form-control">`; Optionen mit `[selected]` binden (siehe Select-Gotcha im Skill). Shell: Skip-Link, `<header><nav class="navbar">` mit Produktname, Link „Registrieren“ und Switchern, darunter `<main class="container" id="main">`. Der bestehende Test `main h1` wird auf den Produktnamen in `header .navbar-brand` umgestellt, da `h1` künftig die Seiten setzen.
- [x] **Step 4:** `npm run test:web`, `npm run build:web` → grün. **Commit** `feat(web): add shell with language and theme switching`

### Task 6: Registrierungs- und Bestätigungsseiten

**Files:** Create `src/web/src/app/features/registration/{registration-api.service,register.page,confirm-email.page}.ts`; Modify `app.routes.ts`, `i18n/*.json`; Test `Tests/web/{register.page,confirm-email.page}.spec.ts`

**Interfaces:** Consumes die Endpoints aus Task 4 und `PreferencesService`. Produces Routen `/register`, `/confirm-email`.

- [x] **Step 1:** API-Service:
```ts
@Injectable({ providedIn: 'root' })
export class RegistrationApiService {
  private readonly http = inject(HttpClient);

  register(body: { email: string; password: string; language: string; theme: string }): Observable<void> {
    return this.withToken(() => this.http.post<void>('/api/auth/register', body));
  }
  confirm(accountId: string, token: string): Observable<void> {
    return this.withToken(() => this.http.post<void>('/api/auth/confirm-email', { accountId, token }));
  }
  resend(email: string): Observable<void> {
    return this.withToken(() => this.http.post<void>('/api/auth/resend-confirmation', { email }));
  }
  private withToken<T>(call: () => Observable<T>): Observable<T> {
    return this.http.get('/api/auth/antiforgery').pipe(switchMap(call));
  }
}
```
- [x] **Step 2: Failing Tests** mit `HttpTestingController` und `TranslocoTestingModule`: (a) leeres Formular sendet nichts und markiert Felder mit `aria-invalid="true"` und per `aria-describedby` verknüpfter Meldung; (b) Passwort unter 12 Zeichen sendet nichts; (c) gültige Eingabe sendet Sprache und Theme aus `PreferencesService`; nach 202 erscheint in einem `role="status"` der Hinweis „Prüfe dein Postfach“ samt „erneut senden“; (d) 400 mit `errors.errors = ['password.invalid']` zeigt die übersetzte Meldung; (e) 429 zeigt „zu viele Anfragen“; (f) Bestätigungsseite: Erfolg bei 204, bei 400 Fehlermeldung und Formular zum erneuten Senden; (g) die Bestätigungsseite entfernt `token` aus der Adresszeile (`router.navigate([], { replaceUrl: true })`); (h) während eines Requests ist der Button deaktiviert.
- [x] **Step 3:** Rot sehen, implementieren. Reactive Forms, `autocomplete="email"` und `autocomplete="new-password"`, Einfügen nie blockieren, jede Seite genau ein `<h1>`, Fokus beim Fehler auf das erste ungültige Feld, nach Erfolg auf die Überschrift der Statusmeldung. Texte nur über Transloco; Fehlercodes als Schlüssel `errors.<code>`.
- [x] **Step 4:** `npm run test:web`, `npm run build:web` → grün. **Commit** `feat(web): add registration and email confirmation pages`

### Task 7: Verifikation und Doku

- [x] **Step 1:** `dotnet build App.slnx --no-incremental`, `dotnet test --solution App.slnx`, `npm run test:web`, `npm run build:web`, `npm audit`, `dotnet list App.slnx package --vulnerable --include-transitive`.
- [x] **Step 2: Manuell im Browser** mit `aspire run`: Sprache und Theme wechseln und neu laden; nur per Tastatur registrieren; Nachricht in Mailpit öffnen, Link folgen; Konsole ohne Fehler; schmaler Viewport.
- [x] **Step 3:** README-Stand aktualisieren (Mailpit-Adresse im Dashboard, Volume `app-postgres-data`, Migrationen). Spec-Tasks 3 und 4 abhaken, bei Task 5 den erledigten Teil vermerken. Abweichungen unten im Plan notieren. **Commit** `docs: record stage 2 results`

## Bewusst nicht in diesem Plan
Anmeldung, Sitzung, Speichern von Sprache/Theme im angemeldeten Konto (Plan 3/4); dauerhafte Mail-Zustellung (Outbox, laut Spec nicht Teil dieser Stufe): Nachrichten in der In-Memory-Queue gehen bei einem API-Neustart verloren, „erneut senden“ ist der Ausweg.

---

## Abweichungen und Ergebnisse der Ausführung (2026-11-25)
- **MailKit 5.0.0:** `SendAsync(new SendRequest(message), ct)`.
- **Roslyn-Konflikt:** JasperFx (>= 5.0.0) und EF Core Design (5.9.0). Gelöst durch transitives Pinning der `Microsoft.CodeAnalysis*`-Pakete auf 5.9.0.
- **Wolverine:** `InvalidServiceLocationException` für `IAccountDirectory`; gezielte Ausnahme per `AlwaysUseServiceLocationFor`.
- **Mailpit-API:** Annahmen bestätigt (Scenarios laufen gegen den echten Dienst). Transloco-APIs durch Build und Tests bestätigt.
- **Angular-Tests:** Browsersprache der Testumgebung ist `en-US` und wird im Setup festgelegt.
- **Offen:** Production-Budget (500 kB) überschritten, rund 707 kB (Fehlergrenze 1 MB).
- **Offen:** Seitentitel (`<title>`) ändert sich je Seite und Sprache noch nicht (WCAG 2.4.2), Prüfung in Plan 7.
