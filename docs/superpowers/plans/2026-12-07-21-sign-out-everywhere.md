# Überall abmelden – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Inhaber beenden mit einem Knopf alle Sitzungen ihres Kontos, der Betrieb mit einem Befehl die aller Konten.

**Architecture:** Application beschreibt den Anwendungsfall und kennt nur `ISessionRevocation`; Infrastructure setzt einen neuen Security Stamp (je Konto über `UserManager`, für alle in **einer** SQL-Anweisung). Api liefert Endpoint und Befehl, Angular einen Abschnitt im Profil.

**Tech Stack:** .NET 11, ASP.NET Core Identity, Wolverine, Angular 22, Bootstrap 6, TUnit, Reqnroll, Vitest, Docker Compose.

**Spec:** `UserStories/archive/2026-12-07-sign-out-everywhere.openspec.md` (Annahmen werden mit der Freigabe dieses Plans bestätigt).

## Global Constraints
- Branch `feature/sign-out-everywhere` (von `feature/account-authentication`); **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- Keine hardcodierten sichtbaren Texte; DE und EN; per Tastatur bedienbar.
- Keine Passwörter, Codes, Tokens, Adressen oder Kennungen in Logs oder Befehlsausgaben; jede Nachricht überschreibt `ToString()`.
- Kein Schemaschritt, keine neuen Datenbankrechte, keine neuen Pakete oder Images. Sonst anhalten und fragen.
- `AccountMailKind` nur **am Ende** erweitern: Gespeicherte Nachrichten enthalten die Zahl.
- `app-postgres-data` enthält ein echtes lokales Konto: nicht anfassen. Gegenproben **nur in einer Kopie**. Gesperrte Löschbefehle nicht umgehen.

## Beim Planen am Code nachgesehen
- Sitzung, offener zweiter Faktor (`StampClaim`) und Links hängen am Security Stamp. Lesende Anfragen enden mit dem Prüfintervall (höchstens 1 Minute, im Specs-Lauf 2 s); ändernde prüft `RevokedSessionProtection` sofort.
- **`ConcurrencyStamp` mitändern:** `UserStore.UpdateAsync` schreibt alle Spalten. Ohne neuen `ConcurrencyStamp` könnte eine gerade laufende Anfrage den alten Security Stamp zurückschreiben und eine beendete Sitzung wiederbeleben.
- `AccountMail` wird mit Zahlenwert der Art gespeichert (`"kind":1`).
- Nichts davon ist erprobt; der Plancode ist nicht gebaut.

## Dateien
| Datei | Zweck |
|---|---|
| `src/Application/Abstractions/ISessionRevocation.cs` (neu), `Features/Session/SignOutEverywhere.cs` (neu), `Features/Mail/{AccountMail,MailTexts}.cs` | Anwendungsfall und Nachricht |
| `src/Infrastructure/Identity/SessionRevocation.cs` (neu), `src/Infrastructure/Database/AllSessions.cs` (neu), `DependencyInjection.cs` | Beenden |
| `src/Api/Endpoints/SessionEndpoints.cs`, `Operations/SessionCommands.cs` (neu), `Program.cs` | Endpoint und Befehl |
| `src/web/src/app/features/profile/sign-out-everywhere.section.ts` (neu), `profile.page.ts`, `features/session/login.page.{ts,html}`, `public/i18n/{de,en}.json` | Oberfläche |
| `Tests/Application.Tests/SignOutEverywhereTests.cs`, `Tests/Specs/Features/UeberallAbmelden.feature` + `Steps/SignOutEverywhereSteps.cs`, `Tests/Api.Tests/SessionCommandTests.cs`, `Tests/Deployment/SessionCommandStackTests.cs`, `Tests/web/sign-out-everywhere.spec.ts`, `Tests/Domain.Tests/Repository/OperationsHandbookTests.cs` | Tests |
| `docs/betrieb/handbuch.md`, `Tests/spec-coverage.md`, `docs/security/review-2026-11.md` (Endpoint-Tabelle) | Doku |

---

### Task 0: Voraussetzungen
- [ ] `git branch --show-current` → `feature/sign-out-everywhere`; nur Spec und Plan offen. `aspire stop --non-interactive`; `dotnet build App.slnx` ohne Warnungen.

### Task 1: Anwendungsfall und Nachricht
**Interfaces – Produces:** `ISessionRevocation.RevokeAsync(string accountId)`; `record SignOutEverywhere(string AccountId)`; `AccountMailKind.SignedOutEverywhere`.

- [ ] **Step 1: Roter Test** `Tests/Application.Tests/SignOutEverywhereTests.cs`
```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;

namespace App.Application.Tests;

public class SignOutEverywhereTests
{
    private sealed class Revocations : ISessionRevocation
    {
        public List<string> Revoked { get; } = [];
        public Task RevokeAsync(string accountId) { Revoked.Add(accountId); return Task.CompletedTask; }
    }

    [Test]
    public async Task Sessions_AreEnded_AndTheOwnerIsInformed()
    {
        var accounts = new FakeAccounts();
        accounts.Add("a@example.test", "ein-langes-passwort", confirmed: true);
        var (sessions, outbox) = (new Revocations(), new RecordingOutbox());

        await SignOutEverywhereHandler.Handle(new("a@example.test"), accounts, sessions, outbox);

        await Assert.That(sessions.Revoked).IsEquivalentTo(["a@example.test"]);
        await Assert.That(outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.SignedOutEverywhere);
        await Assert.That(outbox.Sent.Single().To).IsEqualTo("a@example.test");
    }

    [Test]
    public async Task UnknownAccount_DoesNothing()
    {
        var (sessions, outbox) = (new Revocations(), new RecordingOutbox());

        await SignOutEverywhereHandler.Handle(new("gibt-es-nicht"), new FakeAccounts(), sessions, outbox);

        await Assert.That(sessions.Revoked).IsEmpty();
        await Assert.That(outbox.Sent).IsEmpty();
    }

    [Test]
    [Arguments("de", "überall abgemeldet", "Passwort vergessen")]
    [Arguments("en", "signed out everywhere", "Forgot your password")]
    public async Task Message_NamesWhatToDo(string language, string subject, string advice)
    {
        var (actualSubject, body) = MailTexts.Render(new(AccountMailKind.SignedOutEverywhere, "a@example.test", language));

        await Assert.That(actualSubject.ToLowerInvariant()).Contains(subject);
        await Assert.That(body).Contains(advice);
    }

    // Gespeicherte Nachrichten tragen die Zahl der Art; neue Arten kommen ans Ende.
    [Test]
    public async Task StoredKinds_KeepTheirNumbers()
    {
        await Assert.That((int)AccountMailKind.InitialAdministratorGranted).IsEqualTo(15);
        await Assert.That((int)AccountMailKind.SignedOutEverywhere).IsEqualTo(16);
    }
}
```
Heißt die Liste in `RecordingOutbox` nicht `Sent`, den vorhandenen Namen verwenden.
- [ ] **Step 2:** `dotnet test --project Tests/Application.Tests` → FAIL (Typen fehlen).
- [ ] **Step 3: Implementierung**

`ISessionRevocation.cs`:
```csharp
namespace App.Application.Abstractions;

public interface ISessionRevocation
{
    /// <summary>
    /// Beendet alle Sitzungen des Kontos, offene zweite Faktoren und früher versendete Links. Anmeldeverfahren
    /// bleiben unverändert.
    /// </summary>
    Task RevokeAsync(string accountId);
}
```
`SignOutEverywhere.cs`:
```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.Session;

public record SignOutEverywhere(string AccountId)
{
    public override string ToString() => nameof(SignOutEverywhere); // keine Kennungen in Logs
}

public static class SignOutEverywhereHandler
{
    public static async Task Handle(SignOutEverywhere command, IAccountDirectory accounts, ISessionRevocation sessions,
        IMailOutbox outbox)
    {
        if (await accounts.FindByIdAsync(command.AccountId) is not { } account) return;
        await sessions.RevokeAsync(account.Id);
        await outbox.QueueAsync(new(AccountMailKind.SignedOutEverywhere, account.Email, account.Language.Code));
    }
}
```
`AccountMail.cs`: am Ende der Aufzählung `, SignedOutEverywhere`. `MailTexts.Render`, vor `_ =>`:
```csharp
        (AccountMailKind.SignedOutEverywhere, "en") => ("You were signed out everywhere",
            "All sessions of your account were ended, on every device. If this was not you, reset your password with \"Forgot your password?\" and check your passkeys and two-factor authentication."),
        (AccountMailKind.SignedOutEverywhere, _) => ("Du wurdest überall abgemeldet",
            "Alle Sitzungen deines Kontos wurden beendet, auf jedem Gerät. Warst du das nicht, setze dein Passwort über „Passwort vergessen“ zurück und prüfe deine Passkeys und die Zwei-Faktor-Authentifizierung."),
```
- [ ] **Step 4:** → PASS.

### Task 2: Beenden und Endpoint (BDD)
**Interfaces – Produces:** `POST /api/auth/sign-out-everywhere` → 204.

- [ ] **Step 1: Rote Scenarios** `Tests/Specs/Features/UeberallAbmelden.feature`
```gherkin
Feature: Überall abmelden

  Scenario: Überall abmelden beendet jede Sitzung
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then ist das erste Gerät sofort abgemeldet
    And das zweite Gerät ist innerhalb von 1 Minute abgemeldet

  Scenario: Beendete Sitzung kann nichts mehr ändern
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich überall abmeldet und das zweite Gerät sofort etwas ändern will
    Then wird die Änderung des zweiten Geräts abgelehnt

  Scenario: Anmeldeverfahren bleiben nach dem Abmelden erhalten
    Given ein angemeldetes Konto mit zweitem Faktor und Passkey
    When dieses Konto sich überall abmeldet
    Then gelingt die Anmeldung mit Passwort und demselben zweiten Faktor
    And die Anmeldung mit dem vorhandenen Passkey gelingt

  Scenario: Begonnene Anmeldung verfällt
    Given auf einem zweiten Gerät ist der zweite Faktor noch offen
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then beginnt auf dem zweiten Gerät mit einem gültigen Code keine Sitzung

  Scenario: Link zum Zurücksetzen verfällt mit
    Given ein angemeldetes Konto mit einem unbenutzten Link zum Zurücksetzen
    When dieses Konto sich überall abmeldet
    Then wird der unbenutzte Link abgelehnt

  Scenario: Nachricht über das Abmelden auf allen Geräten
    Given ein Konto ist auf zwei Geräten angemeldet
    When der Inhaber sich auf dem ersten Gerät überall abmeldet
    Then erhält er die Nachricht "Du wurdest überall abgemeldet"

  Scenario: Andere Konten bleiben angemeldet
    Given zwei angemeldete Konten
    When das erste Konto sich überall abmeldet
    Then bleibt das zweite Konto angemeldet

  Scenario: Überall abmelden ohne Anmeldung
    When jemand ohne Sitzung überall abmelden aufruft
    Then wird der Aufruf als nicht angemeldet abgelehnt
```
`Tests/Specs/Steps/SignOutEverywhereSteps.cs`
```csharp
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class SignOutEverywhereSteps : IDisposable
{
    private const string Origin = "https://localhost:4200";
    private const string Path = "/api/auth/sign-out-everywhere";

    private readonly ApiClient _first = new();
    private readonly ApiClient _second = new();
    private readonly string _address = AccountFixture.NewAddress();
    private readonly SoftwareAuthenticator _device = new();
    private string _key = "";
    private long _used;
    private (string AccountId, string Token) _link;
    private HttpStatusCode _status;
    private TimeSpan _elapsed;
    private Stopwatch _since = new();

    private async Task SignInAsync(ApiClient client, string? address = null) =>
        (await client.PostAsync("/api/auth/login", new { email = address ?? _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();

    private static async Task<HttpStatusCode> MeAsync(ApiClient client) => (await client.GetAsync("/api/auth/me")).StatusCode;

    private static async Task SignOutEverywhereAsync(ApiClient client) =>
        await Assert.That((await client.PostAsync(Path, new { })).StatusCode).IsEqualTo(HttpStatusCode.NoContent);

    private async Task EnableTwoFactorAsync()
    {
        var setup = await (await _first.PostAsync("/api/auth/two-factor/setup", new { })).Content.ReadFromJsonAsync<JsonElement>();
        _key = setup.GetProperty("sharedKey").GetString()!;
        _used = Totp.Window();
        (await _first.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(_key, _used) })).EnsureSuccessStatusCode();
    }

    /// <summary>Jeder App-Code gilt nur einmal: das nächste noch unbenutzte Zeitfenster.</summary>
    private string NextCode() => Totp.CodeAt(_key, Math.Max(_used + 1, Totp.Window()));

    private static async Task<string> OptionsAsync(ApiClient client, string path)
    {
        var response = await client.PostAsync(path, new { });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    [Given("ein Konto ist auf zwei Geräten angemeldet")]
    public async Task GivenTwoDevices()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        await SignInAsync(_second);
        _since = Stopwatch.StartNew();
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.OK);
    }

    [When("der Inhaber sich auf dem ersten Gerät überall abmeldet")]
    public Task WhenSignsOutEverywhere() => SignOutEverywhereAsync(_first);

    [Then("ist das erste Gerät sofort abgemeldet")]
    public async Task ThenFirstSignedOut() => await Assert.That(await MeAsync(_first)).IsEqualTo(HttpStatusCode.Unauthorized);

    [Then("das zweite Gerät ist innerhalb von 1 Minute abgemeldet")]
    public async Task ThenSecondSignedOut()
    {
        var watch = Stopwatch.StartNew();
        while (await MeAsync(_second) != HttpStatusCode.Unauthorized && watch.Elapsed < TimeSpan.FromSeconds(60))
            await Task.Delay(500);
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(60));
    }

    [When("der Inhaber sich überall abmeldet und das zweite Gerät sofort etwas ändern will")]
    public async Task WhenSecondActsAtOnce()
    {
        await SignOutEverywhereAsync(_first);
        _status = (await _second.PutAsync("/api/profile/display-name", new { displayName = "Alt" })).StatusCode;
        _elapsed = _since.Elapsed;
    }

    [Then("wird die Änderung des zweiten Geräts abgelehnt")]
    public async Task ThenChangeRefused()
    {
        await Assert.That(_status).IsEqualTo(HttpStatusCode.Unauthorized);
        // Im Testlauf wird alle 2 s ohnehin geprüft. Dauerte es länger, hätte dieses Scenario nichts bewiesen.
        await Assert.That(_elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    [Given("ein angemeldetes Konto mit zweitem Faktor und Passkey")]
    public async Task GivenFactors()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        var options = await OptionsAsync(_first, "/api/auth/passkeys/creation-options");
        (await _first.PostAsync("/api/auth/passkeys/register", new { credentialJson = _device.Create(options, Origin) }))
            .EnsureSuccessStatusCode();
        await EnableTwoFactorAsync();
    }

    [When("dieses Konto sich überall abmeldet")]
    public Task WhenThisAccountSignsOut() => SignOutEverywhereAsync(_first);

    [Then("gelingt die Anmeldung mit Passwort und demselben zweiten Faktor")]
    public async Task ThenPasswordAndFactorWork()
    {
        await SignInAsync(_second);
        var answer = await _second.PostAsync("/api/auth/login/two-factor", new { code = NextCode() });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("die Anmeldung mit dem vorhandenen Passkey gelingt")]
    public async Task ThenPasskeyWorks()
    {
        using var other = new ApiClient();
        var options = await OptionsAsync(other, "/api/auth/passkeys/request-options");
        var answer = await other.PostAsync("/api/auth/passkeys/sign-in",
            new { credentialJson = _device.Get(options, Origin, "localhost") });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Given("auf einem zweiten Gerät ist der zweite Faktor noch offen")]
    public async Task GivenPendingSecondFactor()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        await EnableTwoFactorAsync();
        await SignInAsync(_second); // 200: zweiter Faktor offen
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("beginnt auf dem zweiten Gerät mit einem gültigen Code keine Sitzung")]
    public async Task ThenPendingRejected()
    {
        var answer = await _second.PostAsync("/api/auth/login/two-factor", new { code = NextCode() });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Given("ein angemeldetes Konto mit einem unbenutzten Link zum Zurücksetzen")]
    public async Task GivenResetLink()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        (await _second.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        _link = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
    }

    [Then("wird der unbenutzte Link abgelehnt")]
    public async Task ThenLinkRejected()
    {
        var answer = await _second.PostAsync("/api/auth/reset-password",
            new { accountId = _link.AccountId, token = _link.Token, password = "ein-neues-langes-passwort" });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Then("erhält er die Nachricht {string}")]
    public async Task ThenMail(string subject) => await Mailbox.WaitForAsync(_address, subject);

    [Given("zwei angemeldete Konten")]
    public async Task GivenTwoAccounts()
    {
        var other = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await AccountFixture.CreateConfirmedAsync(_second, other);
        await SignInAsync(_first);
        await SignInAsync(_second, other);
    }

    [When("das erste Konto sich überall abmeldet")]
    public Task WhenFirstAccountSignsOut() => SignOutEverywhereAsync(_first);

    [Then("bleibt das zweite Konto angemeldet")]
    public async Task ThenSecondStays()
    {
        await Task.Delay(TimeSpan.FromSeconds(3)); // länger als das Prüfintervall des Testlaufs
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.OK);
    }

    [When("jemand ohne Sitzung überall abmelden aufruft")]
    public async Task WhenAnonymous() => _status = (await _first.PostAsync(Path, new { })).StatusCode;

    [Then("wird der Aufruf als nicht angemeldet abgelehnt")]
    public async Task ThenUnauthorized() => await Assert.That(_status).IsEqualTo(HttpStatusCode.Unauthorized);

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
        _device.Dispose();
    }
}
```
Gibt es einen Schritttext schon (etwa „erhält er die Nachricht“), diesen anpassen, damit er eindeutig ist; die Scenario-Namen bleiben.
- [ ] **Step 2:** `dotnet test --project Tests/Specs` → die 8 neuen FAIL (404), alle übrigen PASS.
- [ ] **Step 3: Implementierung**

`src/Infrastructure/Identity/SessionRevocation.cs`:
```csharp
using App.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

/// <summary>Ein neuer Security Stamp beendet Sitzungen, offene zweite Faktoren und Links des Kontos.</summary>
public sealed class SessionRevocation(UserManager<ApplicationUser> users) : ISessionRevocation
{
    public async Task RevokeAsync(string accountId)
    {
        var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
            throw new InvalidOperationException("Die Sitzungen konnten nicht beendet werden.");
    }
}
```
`DependencyInjection.AddInfrastructure`: `builder.Services.AddScoped<ISessionRevocation, SessionRevocation>();`. `Program.cs`: `options.CodeGeneration.AlwaysUseServiceLocationFor<ISessionRevocation>();`. `SessionEndpoints`, nach `/logout`:
```csharp
        app.MapPost("/api/auth/sign-out-everywhere", async (ClaimsPrincipal user, ISessionService session,
            IMessageBus bus, CancellationToken ct) =>
        {
            await bus.InvokeAsync(new SignOutEverywhere(user.AccountId()), ct);
            await session.EndAsync(); // auch die aktuelle Sitzung, sofort
            return Results.NoContent();
        }).RequireRateLimiting(AuthRateLimit.Policy)
            .WithSummary("Auf allen Geräten abmelden").Produces(204).ProducesProblem(429);
```
- [ ] **Step 4:** `dotnet test --solution App.slnx` → alles PASS außer der Spec-Abdeckung (Rest folgt).

### Task 3: Befehl für den Betrieb
**Interfaces – Produces:** `dotnet /app/Api.dll sessions-end-all`; Exit 0 oder 2; `SessionCommands.Names`, `SessionCommands.RunAsync(IConfiguration, TextWriter?)`; `AllSessions.EndAsync(AppDbContext) → Task<int>`.

- [ ] **Step 1: Rote Tests** `Tests/Api.Tests/SessionCommandTests.cs`
```csharp
using App.Api.Operations;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class SessionCommandTests
{
    [Test]
    public async Task WithoutDatabase_NothingIsEnded_AndExitsTwo()
    {
        var output = new StringWriter();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=appdb;Username=u;Password=sehr-geheim;Timeout=1",
        }).Build();

        var code = await SessionCommands.RunAsync(settings, output);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output.ToString()).Contains("nicht möglich").And.DoesNotContain("sehr-geheim");
    }
}
```
`Tests/Deployment/SessionCommandStackTests.cs`
```csharp
using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class SessionCommandStackTests
{
    [Test]
    public async Task EndAll_SignsEveryoneOut_AndNewSignInsWork()
    {
        var stack = await Stack.GetAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent
        var addresses = new[] { Visitor.NewAddress(), Visitor.NewAddress() };
        var visitors = addresses.Select(_ => new Visitor(stack)).ToList();
        for (var i = 0; i < addresses.Length; i++)
        {
            await visitors[i].CreateAccountAsync(addresses[i]);
            (await visitors[i].SignInAsync(addresses[i])).EnsureSuccessStatusCode();
        }
        const string stamps = "SELECT string_agg(\"SecurityStamp\" || \"ConcurrencyStamp\", ',' ORDER BY \"Id\") FROM \"AspNetUsers\"";
        var before = (await DatabaseTests.AdminSqlAsync(stack, stamps)).Split(',');
        var accounts = await DatabaseTests.AdminSqlAsync(stack, "SELECT count(*) FROM \"AspNetUsers\"");

        var result = await stack.ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", "sessions-end-all"]);

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains($"Konten: {accounts}");
        await Assert.That(result.Output).DoesNotContain("@").And.DoesNotContain(addresses[0]);
        // Beide Stempel jedes Kontos sind neu: Eine laufende Anfrage kann den alten Stand nicht zurückschreiben.
        var after = (await DatabaseTests.AdminSqlAsync(stack, stamps)).Split(',');
        await Assert.That(after.Length).IsEqualTo(before.Length);
        await Assert.That(after.Intersect(before)).IsEmpty();
        await Assert.That((await DatabaseTests.AdminSqlAsync(stack,
            "SELECT count(*) FROM \"AspNetUsers\" WHERE \"ConcurrencyStamp\" IS NULL OR \"SecurityStamp\" IS NULL"))).IsEqualTo("0");
        await Task.Delay(TimeSpan.FromSeconds(61)); // im Betrieb prüft die API jede Minute
        foreach (var visitor in visitors)
            await Assert.That((await visitor.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await visitors[0].SignInAsync(addresses[0])).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        visitors.ForEach(v => v.Dispose());
    }
}
```
- [ ] **Step 2:** → FAIL (`SessionCommands` fehlt; im Container `Aufruf` bzw. Start der API statt Befehl).
- [ ] **Step 3: Implementierung**

`src/Infrastructure/Database/AllSessions.cs`:
```csharp
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public static class AllSessions
{
    /// <summary>
    /// Alle Konten in einer Anweisung, also alle oder keines. Auch der ConcurrencyStamp: Sonst könnte eine gerade
    /// laufende Änderung den alten Security Stamp zurückschreiben und eine beendete Sitzung wiederbeleben.
    /// </summary>
    public static Task<int> EndAsync(AppDbContext database) => database.Database.ExecuteSqlRawAsync(
        "UPDATE \"AspNetUsers\" SET \"SecurityStamp\" = upper(replace(gen_random_uuid()::text, '-', '')), "
        + "\"ConcurrencyStamp\" = gen_random_uuid()::text");
}
```
`src/Api/Operations/SessionCommands.cs`:
```csharp
using App.Infrastructure;
using App.Infrastructure.Database;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Api.Operations;

/// <summary>Befehl für den Betrieb, im Container der API. Von außen nicht erreichbar.</summary>
public static class SessionCommands
{
    public static readonly string[] Names = ["sessions-end-all"];

    public static async Task<int> RunAsync(IConfiguration configuration, TextWriter? output = null)
    {
        output ??= Console.Out;
        try
        {
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("appdb")));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var count = await AllSessions.EndAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            await output.WriteLineAsync(
                $"Sitzungen beendet. Konten: {count}. Lesen ist noch höchstens 1 Minute möglich.");
            return 0;
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Beenden der Sitzungen nicht möglich: {Commands.Describe(e)}");
            return 2;
        }
    }
}
```
`Program.cs`: Bedingung um `|| SessionCommands.Names.Contains(command)` ergänzen; im `switch` vor `_`: `"sessions-end-all" => await SessionCommands.RunAsync(settings),`.
- [ ] **Step 4:** Api-Tests und `dotnet test --project Tests/Deployment -- --treenode-filter "/*/*/SessionCommandStackTests/*"` → PASS.

### Task 4: Oberfläche
- [ ] **Step 1: Rote Tests** `Tests/web/sign-out-everywhere.spec.ts`
```ts
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { SignOutEverywhereSection } from '../../src/web/src/app/features/profile/sign-out-everywhere.section';
import { LoginPage } from '../../src/web/src/app/features/session/login.page';
import { settle } from './fake-webauthn';
import { expectPost, render, setup } from './testing';

describe('Überall abmelden', () => {
  beforeEach(() => {
    setup();
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  const click = (element: HTMLElement, name: string) =>
    element.querySelector<HTMLButtonElement>(`[data-test="${name}"]`)!.click();

  it('Rückfrage abbrechen', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);

    click(element, 'sign-out-everywhere');
    await fixture.whenStable();
    expect(element.querySelector('dialog')!.open).toBe(true);
    click(element, 'cancel');
    await fixture.whenStable();

    expect(element.querySelector('dialog')!.open).toBe(false);
    http.expectNone('/api/auth/antiforgery');
  });

  it('meldet nach der Bestätigung ab und führt zur Anmeldung', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'sign-out-everywhere');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/auth/sign-out-everywhere').flush(null);
    await fixture.whenStable();

    expect(clear).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { signedOut: 'everywhere' } });
  });

  it('bleibt bei einem Fehler angemeldet und meldet ihn', async () => {
    const { fixture, element, http } = await render(SignOutEverywhereSection);
    const clear = vi.spyOn(TestBed.inject(SessionService), 'clear');

    click(element, 'sign-out-everywhere');
    click(element, 'confirm');
    await settle();
    expectPost(http, '/api/auth/sign-out-everywhere').flush(null, { status: 500, statusText: 'x' });
    await fixture.whenStable();

    expect(clear).not.toHaveBeenCalled();
    expect(element.querySelector('[role="alert"]')).not.toBeNull();
  });

  it('sagt auf der Anmeldeseite, dass überall abgemeldet wurde', async () => {
    TestBed.overrideProvider(ActivatedRoute, {
      useValue: { snapshot: { queryParamMap: convertToParamMap({ signedOut: 'everywhere' }) } },
    });
    const { element } = await render(LoginPage);

    expect(element.querySelector('[data-test="signed-out"]')?.textContent).toContain('überall abgemeldet');
  });
});
```
- [ ] **Step 2:** `npm run test:web` → FAIL.
- [ ] **Step 3: Implementierung**

`sign-out-everywhere.section.ts`:
```ts
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuthApi } from '../../core/auth-api';
import { errorKeys } from '../../core/error-keys';
import { SessionService } from '../../core/session.service';

@Component({
  selector: 'app-sign-out-everywhere-section',
  imports: [TranslocoDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="panel" aria-labelledby="sign-out-everywhere-heading" *transloco="let t">
      <h2 id="sign-out-everywhere-heading">{{ t('signOutEverywhere.title') }}</h2>
      <p>{{ t('signOutEverywhere.explanation') }}</p>
      @if (errors().length) {
        <div class="alert theme-danger" role="alert">
          @for (key of errors(); track key) {
            <p class="mb-0">{{ t(key) }}</p>
          }
        </div>
      }
      <button type="button" class="btn-outline theme-danger" data-test="sign-out-everywhere" [disabled]="busy()"
        (click)="ask()">
        {{ t('signOutEverywhere.action') }}
      </button>

      <dialog #dialog class="dialog" aria-labelledby="sign-out-everywhere-title">
        <div class="dialog-header">
          <h3 class="dialog-title" id="sign-out-everywhere-title">{{ t('signOutEverywhere.confirmTitle') }}</h3>
        </div>
        <div class="dialog-body">
          <p class="mb-0">{{ t('signOutEverywhere.warning') }}</p>
        </div>
        <div class="dialog-footer">
          <button type="button" class="btn-solid theme-secondary" data-test="cancel" (click)="close()">
            {{ t('twoFactor.cancel') }}
          </button>
          <button type="button" class="btn-solid theme-danger" data-test="confirm" (click)="confirm()">
            {{ t('signOutEverywhere.action') }}
          </button>
        </div>
      </dialog>
    </section>
  `,
})
export class SignOutEverywhereSection {
  private readonly api = inject(AuthApi);
  private readonly sessions = inject(SessionService);
  private readonly router = inject(Router);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);

  protected ask(): void {
    this.errors.set([]);
    this.dialog()?.nativeElement.showModal();
  }

  protected close(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirm(): void {
    this.close();
    this.busy.set(true);
    this.api.post('/api/auth/sign-out-everywhere', {}).subscribe({
      next: () => {
        this.sessions.clear();
        void this.router.navigate(['/login'], { queryParams: { signedOut: 'everywhere' } });
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.errors.set(errorKeys(error));
      },
    });
  }
}
```
`profile.page.ts`: importieren und `<app-sign-out-everywhere-section />` nach `<app-two-factor-section />`. `login.page.ts`:
```ts
  protected readonly signedOutEverywhere = this.route.snapshot.queryParamMap.get('signedOut') === 'everywhere';
```
(unterhalb von `router`). `login.page.html`, direkt nach der Überschrift:
```html
  @if (signedOutEverywhere) {
    <p class="alert theme-success" role="status" data-test="signed-out">{{ t('login.signedOutEverywhere') }}</p>
  }
```
Texte: `de.json`
```json
"signOutEverywhere": {
  "title": "Überall abmelden",
  "explanation": "Beendet alle Sitzungen deines Kontos auf jedem Gerät, auch diese. Passwort, Passkeys und Zwei-Faktor-Authentifizierung bleiben.",
  "action": "Überall abmelden",
  "confirmTitle": "Auf allen Geräten abmelden?",
  "warning": "Du musst dich danach neu anmelden. Andere Geräte verlieren den Zugriff innerhalb von 1 Minute."
}
```
und im Abschnitt `login` der Schlüssel `signedOutEverywhere` mit dem Wert `"Du wurdest überall abgemeldet. Melde dich neu an."`. `en.json` entsprechend:
```json
"signOutEverywhere": {
  "title": "Sign out everywhere",
  "explanation": "Ends all sessions of your account on every device, including this one. Password, passkeys and two-factor authentication stay.",
  "action": "Sign out everywhere",
  "confirmTitle": "Sign out on all devices?",
  "warning": "You will have to sign in again. Other devices lose access within 1 minute."
}
```
`login.signedOutEverywhere`: `"You were signed out everywhere. Sign in again."`.
- [ ] **Step 4:** `npm run test:web` und `dotnet test --project Tests/Domain.Tests -- --treenode-filter "/*/*/TranslationTests/*"` → PASS; `npm run build:web` erfolgreich.
- [ ] **Step 5:** Im eingebauten Browser mit **Wegwerf-Datenbank** (`Persistence__UseVolume=false aspire start`) ansehen: Abschnitt, Dialog per Tastatur, Meldung auf der Anmeldeseite, DE/EN, schmale Ansicht. Danach `aspire stop`.

### Task 5: Handbuch
- [ ] **Step 1: Roter Test:** in `OperationsHandbookTests.EveryOperationsCommand_IsDescribed` die Befehle der API aus beiden Dateien lesen:
```csharp
        var container = new[] { "src/Api/Operations/DeliveryCommands.cs", "src/Api/Operations/SessionCommands.cs" }
            .SelectMany(file => ApiCommand().Matches(RepositoryFiles.Read(file)))
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        // …
        await Assert.That(container.Count).IsGreaterThanOrEqualTo(4);
```
mit `[GeneratedRegex("\"((?:delivery|sessions)-[a-z-]+)\"")]`. → FAIL (`sessions-end-all` fehlt im Handbuch).
- [ ] **Step 2:** Handbuch: unter „Im Container der API“ den Befehl mit Exitcodes 0/2 ergänzen (Befehlsblock wie bei `delivery-check`); unter „Sicherheitsvorfall“ als eigenen Schritt „Alle Sitzungen beenden“ mit Grenzen (1 Minute Lesen, keine E-Mails, nicht im Admin-Protokoll, Anmeldeverfahren bleiben, Links verfallen); den ersten Punkt unter „Was die Anwendung dafür nicht kann“ auf „alle Passwörter zurücksetzen“ kürzen. Den Befehl in einer Wegwerf-Umgebung genau so ausführen (der Betriebstest deckt ihn ab). Checkliste (Etappe 4b, „Verbleibende Reste“) ohne „kein Befehl, um alle Sitzungen zu beenden“.
- [ ] **Step 3:** Domain-Tests → nur Spec-Abdeckung rot.

### Task 6: Gegenproben (nur in einer Kopie)
| # | Schutz entfernen | Muss rot werden |
|---|---|---|
| a | `RevokeAsync` im Handler | „Überall abmelden beendet jede Sitzung“, „Link … verfällt“, „Begonnene Anmeldung verfällt“ |
| b | `session.EndAsync()` im Endpoint | „… sofort abgemeldet“ (Prüfintervall: der Schritt prüft unmittelbar) |
| c | Nachricht im Handler | „Nachricht über das Abmelden“ und `Sessions_AreEnded_…` |
| d | `ConcurrencyStamp` in `AllSessions` | `EndAll_SignsEveryoneOut_…` |
| e | `WHERE` auf ein einziges Konto in `AllSessions` (`WHERE "Id" = (SELECT min("Id") FROM "AspNetUsers")`) | `EndAll_SignsEveryoneOut_…` |
| f | `.AllowAnonymous()` am Endpoint | „Überall abmelden ohne Anmeldung“ |
| g | im Dialog „Abbrechen“ ruft `confirm()` | `Rückfrage abbrechen` |
| h | Befehl aus dem Handbuch streichen | `EveryOperationsCommand_IsDescribed` |

- [ ] Jeden Fehlergrund lesen; Rot nur aus einem Nebengrund zählt nicht. Bleibt b grün, weil das Prüfintervall zuerst greift: Test schärfen.

### Task 7: Doku, Gesamtlauf, Commits
- [ ] `Tests/spec-coverage.md`: drei Zeilen (die acht Reqnroll-Scenarios zählen über die Feature-Datei): „Rückfrage abbrechen“ → `Tests/web/sign-out-everywhere.spec.ts` / `Rückfrage abbrechen`; „Betrieb beendet alle Sitzungen“ → `Tests/Deployment/SessionCommandStackTests.cs` / `EndAll_SignsEveryoneOut_AndNewSignInsWork`; „Sitzungen lassen sich nicht beenden“ → `Tests/Api.Tests/SessionCommandTests.cs` / `WithoutDatabase_NothingIsEnded_AndExitsTwo`.
- [ ] Security-Review, Endpoint-Tabelle: Zeile „Überall abmelden“ (nein, Rate Limit ja, frische Anmeldung nein). Spec: Status `in-progress`, DoD (ohne Abnahme). Plan: Ergebnisse.
- [ ] `scripts/verify.sh` (im Hintergrund) vollständig grün; danach lokale App mit vorhandenem Volume: Anmeldeseite 200, Konto nur lesend, `aspire stop`.
- [ ] Commits: `feat(auth): sign out everywhere`, dann `docs: record stage 21 results`. Nicht pushen. Auf Abnahme warten, nicht archivieren.

---

## Ergebnisse und Abweichungen (Ausführung am 2026-12-07)
- **Task 1:** TUnit verbietet Prüfungen auf Konstanten; die Zahlen der Nachrichtenarten werden über `Enum.Parse` geprüft.
- **Task 2:** Die festen Endpoint-Listen in `OpenApiTests` und `SecureByDefaultTests` um den neuen Endpoint ergänzt (gewollte Hürde). „Ohne Anmeldung“ war schon vor der Umsetzung grün; belegt durch Gegenprobe f.
- **Task 4:** Test zur Gliederung der Profilseite von 4 auf 5 Abschnitte angepasst. Beim Ansehen fehlte dem neuen Abschnitt das Symbol der übrigen; in `styles.scss` ergänzt.
- **Task 4, Step 5:** Im eingebauten Browser mit Wegwerf-Datenbank: Dialog per Tastatur (Fokus auf „Abbrechen“), Abmelden, Meldung auf der Anmeldeseite in DE und EN, `/api/auth/me` danach 401, 375 px ohne Überlauf. Screenreader nicht geprüft.
- **Gegenproben:** 8 belegt (nur in einer Kopie). **d blieb zuerst grün:** Der Test verglich beide Stempel als zusammengesetzte Zeichenfolge; ein fehlender `ConcurrencyStamp` fiel nicht auf. Jetzt getrennt verglichen; danach rot an genau dieser Prüfung.
- **Task 7, erster Gesamtlauf:** rot (599 von 600). `SmokeTests` suchte „Abmelden“ ohne `Exact = true` und traf auch „Überall abmelden“. Test auf exakte Suche umgestellt, wie die übrigen.
- **Task 7, zweiter Gesamtlauf:** `scripts/verify.sh` grün: 600 Tests, 180 Frontend-Tests, 133 Betriebstests.
- **Task 7, lokale Daten:** App mit vorhandenem Volume gestartet; Anmeldeseite 200, Konto (nur lesend abgefragt) unverändert, App wieder beendet. Die ersten zwei Abrufe liefen versehentlich ohne Zertifikatsprüfung (`curl -k`, nur localhost); mit Prüfung wiederholt.
