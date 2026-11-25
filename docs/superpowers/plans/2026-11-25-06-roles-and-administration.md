# Rollen und Administration – Implementierungsplan (Stufe 6)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Administratoren mit starker Anmeldung finden Konten, vergeben die Admin-Rolle, sperren und entsperren, setzen 2FA zurück und senden Bestätigungen erneut; der erste Administrator entsteht per Konfiguration.

**Architecture:** Gespeichert wird nur die Rolle `Administrator`; `User` besitzt jedes Konto per Definition. Rolle und Sperre werden bei **jeder** Admin-Anfrage aus der Datenbank gelesen (keine Rollen-Claims, kein `AddRoles`). Alle Änderungen laufen unter einer PostgreSQL-Advisory-Sperre, in der erneut geprüft wird, dass der Handelnde noch aktiver Administrator ist; zusammen mit dem Verbot von Aktionen gegen sich selbst bleibt so immer ein Administrator übrig. Die administrative Sperre ist ein eigenes Feld und wird bei jeder Anmeldung sowie bei jeder Prüfung laufender Sitzungen beachtet.

**Tech Stack:** .NET 11, C# 15, Wolverine 6.65.1, ASP.NET Core Identity 11, EF Core 11 + PostgreSQL, TUnit, Reqnroll.TUnit, Angular 22, Bootstrap 6, Transloco.

**Spec:** `UserStories/account-authentication.openspec.md` (Requirements „Rollen“, „Zugriff auf die Administration“, „Benutzerverwaltung“, „Administrative Aktionen“, „Profilseite“; Task 10). ADR: `docs/adr/0005-roles-and-strong-authentication.md`.

## Global Constraints
- Branch `feature/account-authentication`; nie auf `main` committen, nicht pushen. Autor ist lokal im Repo gesetzt. Commit-Messages: Conventional Commits, englisch, mit der Zeile `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- Commit nur nach grünem Lauf: `dotnet test … && git commit …` bzw. `npm run test:web && git commit …` (mit `&&`, nie mit `;`).
- Keine neuen Pakete, keine Downloads.
- Alle Tests in `Tests/`. Test vor Implementierung; jeden neuen Test zuerst rot sehen.
- Keine Secrets im Repository. Keine leeren `catch`-Blöcke.
- Alle sichtbaren Texte über i18n (DE und EN), Nachrichten in der Sprache des Zielkontos.
- Rollennamen exakt `User` und `Administrator`. Konfigurationsschlüssel `Admin:InitialEmail`. Fenster für frische Anmeldung: 5 Minuten (`RecentAuthentication`).
- Fehlermeldungen der Anmeldung dürfen eine administrative Sperre nicht erkennbar machen.
- Befehle: `dotnet build App.slnx`, `dotnet test --solution App.slnx`, `npm run test:web`, `npm run build:web`.

## Vorab geprüft (2026-11-25)
| Annahme | Ergebnis |
|---|---|
| Rollentabellen vorhanden | ja, `AspNetRoles` und `AspNetUserRoles` aus `InitialIdentity` |
| Eine eigene Sperrprüfung beendet laufende Sitzungen | **gemessen** (Wegwerfprogramm): Wird `SignInManager.ValidateSecurityStampAsync` überschrieben und `AddSignInManager<T>()` genutzt, ruft die Cookie-Prüfung die Überschreibung auf; liefert sie `null`, endet die Sitzung auch bei unverändertem Security Stamp. `AuthenticationProperties.Items` bleiben bei erhaltener Sitzung bestehen. Konstruktor: 7 Parameter. |
| Suchbegriffe in Logs | `appsettings` begrenzt `Microsoft.AspNetCore` nicht: Query-Strings stünden im Request-Log. Deshalb Suche per `POST`. |

## Dateistruktur
```
src/Domain/Accounts/            AccountRoles.cs  SignInStrength.cs  AdministrationRules.cs
src/Application/Abstractions/   IAdministrationStore.cs            (neu)
src/Application/Features/Administration/  SearchAccounts.cs  ChangeAccount.cs  InitialAdministrator.cs
src/Infrastructure/Identity/    AdministrationStore.cs  AdminAuditEntry.cs  AccountSignInManager.cs
src/Api/Security/               AdminAccess.cs
src/Api/Endpoints/              AdminEndpoints.cs
src/web/src/app/features/admin/ admin.service.ts  admin-errors.ts  admin-notices.component.ts
                                user-list.page.{ts,html}  user-detail.page.{ts,html}
```

---

### Task 1: Domain-Regeln

**Files:**
- Create: `src/Domain/Accounts/AccountRoles.cs`, `src/Domain/Accounts/SignInStrength.cs`, `src/Domain/Accounts/AdministrationRules.cs`
- Test: `Tests/Domain.Tests/AdministrationRuleTests.cs`

**Interfaces:**
- Produces: `AccountRoles.User`, `AccountRoles.Administrator`, `AccountRoles.For(bool) → IReadOnlyList<string>`; `SignInStrength.IsStrong(SignInMethod)`; `enum AdminAction`; `record AdminTarget(bool Confirmed, bool IsAdministrator, bool Blocked, bool TwoFactorEnabled, bool LockedOut)`; `enum AdminDecision`; `AdministrationRules.Decide(AdminAction, AdminTarget, bool self) → AdminDecision`.

- [x] **Step 1: Failing Test** – `Tests/Domain.Tests/AdministrationRuleTests.cs`
```csharp
using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AdministrationRuleTests
{
    private static readonly AdminTarget Plain =
        new(Confirmed: true, IsAdministrator: false, Blocked: false, TwoFactorEnabled: false, LockedOut: false);

    [Test]
    public async Task EveryAccount_IsUser()
    {
        await Assert.That(AccountRoles.For(false)).IsEquivalentTo(["User"]);
        await Assert.That(AccountRoles.For(true)).IsEquivalentTo(["User", "Administrator"]);
    }

    [Test]
    [Arguments(SignInMethod.Password, false)]
    [Arguments(SignInMethod.PasswordAndSecondFactor, true)]
    [Arguments(SignInMethod.Passkey, true)]
    public async Task OnlyTwoFactorsOrPasskey_AreStrong(SignInMethod method, bool strong) =>
        await Assert.That(SignInStrength.IsStrong(method)).IsEqualTo(strong);

    [Test]
    [Arguments(AdminAction.RevokeAdministrator)]
    [Arguments(AdminAction.Block)]
    [Arguments(AdminAction.ResetTwoFactor)]
    public async Task ActionsAgainstOneself_AreRefused(AdminAction action)
    {
        var self = Plain with { IsAdministrator = true, TwoFactorEnabled = true };

        await Assert.That(AdministrationRules.Decide(action, self, self: true)).IsEqualTo(AdminDecision.Self);
    }

    [Test]
    public async Task AdministratorRole_RequiresConfirmedAccount()
    {
        var decision = AdministrationRules.Decide(
            AdminAction.GrantAdministrator, Plain with { Confirmed = false }, self: false);

        await Assert.That(decision).IsEqualTo(AdminDecision.Unconfirmed);
    }

    [Test]
    [Arguments(AdminAction.GrantAdministrator)]
    [Arguments(AdminAction.Block)]
    public async Task ApplicableAction_IsApplied(AdminAction action) =>
        await Assert.That(AdministrationRules.Decide(action, Plain, self: false)).IsEqualTo(AdminDecision.Apply);

    [Test]
    [Arguments(AdminAction.RevokeAdministrator)]
    [Arguments(AdminAction.Unblock)]
    [Arguments(AdminAction.ResetTwoFactor)]
    public async Task ActionWithoutEffect_ChangesNothing(AdminAction action) =>
        await Assert.That(AdministrationRules.Decide(action, Plain, self: false)).IsEqualTo(AdminDecision.Unchanged);

    [Test]
    public async Task Unblock_AlsoLiftsTheAutomaticLockout() =>
        await Assert.That(AdministrationRules.Decide(AdminAction.Unblock, Plain with { LockedOut = true }, self: false))
            .IsEqualTo(AdminDecision.Apply);

    [Test]
    public async Task Confirmation_IsOnlyResentToUnconfirmedAccounts()
    {
        await Assert.That(AdministrationRules.Decide(AdminAction.ResendConfirmation, Plain, self: false))
            .IsEqualTo(AdminDecision.NotApplicable);
        await Assert.That(AdministrationRules.Decide(
            AdminAction.ResendConfirmation, Plain with { Confirmed = false }, self: false))
            .IsEqualTo(AdminDecision.Apply);
    }
}
```
- [x] **Step 2:** `dotnet test --project Tests/Domain.Tests` → FAIL (Typen fehlen).
- [x] **Step 3: Implementierung**

`AccountRoles.cs`
```csharp
namespace App.Domain.Accounts;

/// <summary>Feste Rollen. Gespeichert wird nur Administrator; Benutzer ist jedes Konto per Definition.</summary>
public static class AccountRoles
{
    public const string User = "User";
    public const string Administrator = "Administrator";

    public static IReadOnlyList<string> For(bool isAdministrator) =>
        isAdministrator ? [User, Administrator] : [User];
}
```
`SignInStrength.cs`
```csharp
namespace App.Domain.Accounts;

public static class SignInStrength
{
    public static bool IsStrong(SignInMethod method) =>
        method is SignInMethod.PasswordAndSecondFactor or SignInMethod.Passkey;
}
```
`AdministrationRules.cs`
```csharp
namespace App.Domain.Accounts;

public enum AdminAction { GrantAdministrator, RevokeAdministrator, Block, Unblock, ResetTwoFactor, ResendConfirmation }

public record AdminTarget(bool Confirmed, bool IsAdministrator, bool Blocked, bool TwoFactorEnabled, bool LockedOut);

public enum AdminDecision { Apply, Unchanged, Self, Unconfirmed, NotApplicable }

public static class AdministrationRules
{
    // Zusammen mit der Pflicht, dass der Handelnde aktiver Administrator ist, bleibt so immer einer übrig.
    public static AdminDecision Decide(AdminAction action, AdminTarget target, bool self) => action switch
    {
        AdminAction.RevokeAdministrator or AdminAction.Block or AdminAction.ResetTwoFactor when self =>
            AdminDecision.Self,
        AdminAction.GrantAdministrator when !target.Confirmed => AdminDecision.Unconfirmed,
        AdminAction.GrantAdministrator => ApplyIf(!target.IsAdministrator),
        AdminAction.RevokeAdministrator => ApplyIf(target.IsAdministrator),
        AdminAction.Block => ApplyIf(!target.Blocked),
        AdminAction.Unblock => ApplyIf(target.Blocked || target.LockedOut),
        AdminAction.ResetTwoFactor => ApplyIf(target.TwoFactorEnabled),
        AdminAction.ResendConfirmation =>
            target.Confirmed ? AdminDecision.NotApplicable : AdminDecision.Apply,
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static AdminDecision ApplyIf(bool changes) => changes ? AdminDecision.Apply : AdminDecision.Unchanged;
}
```
- [x] **Step 4:** `dotnet test --project Tests/Domain.Tests` → PASS.
- [x] **Step 5:** `git add src/Domain Tests/Domain.Tests && git commit -m "feat(domain): add role and administration rules"`

---

### Task 2: Use Cases und Sperre bei der Anmeldung

**Files:**
- Create: `src/Application/Abstractions/IAdministrationStore.cs`, `src/Application/Features/Administration/{SearchAccounts,ChangeAccount,InitialAdministrator}.cs`
- Modify: `src/Application/Abstractions/IAccountDirectory.cs`, `src/Application/Features/Session/{SignInWithPassword,SignInWithSecondFactor}.cs`, `src/Application/Features/Passkeys/SignInWithPasskey.cs`, `src/Application/Features/Mail/{AccountMail,MailTexts}.cs`
- Test: `Tests/Application.Tests/{FakeAdministration,AdministrationTests,BlockedSignInTests}.cs`, `Tests/Application.Tests/Fakes.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces: `AccountRef(..., bool TwoFactorEnabled = false, bool Blocked = false)`; `IAdministrationStore`; `SearchAccounts(string? Search, int? Page) → AccountPage`; `GetAccountDetails(string AccountId) → AccountDetails?`; `ChangeAccount(string ActorId, string TargetId, AdminAction Action) → ChangeAccountStatus`; `EnsureInitialAdministrator` + `InitialAdministrator.From(string?)`.

- [x] **Step 1: Interface** – `IAdministrationStore.cs`
```csharp
using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record AccountSummary(string Id, string Email, string? DisplayName, bool Confirmed,
    IReadOnlyList<string> Roles, bool TwoFactorEnabled, bool Blocked);

/// <summary>Bewusst ohne Hashes, Schlüssel, Codes oder Credential-Daten.</summary>
public record AccountDetails(string Id, string Email, string? DisplayName, bool Confirmed,
    IReadOnlyList<string> Roles, bool TwoFactorEnabled, int PasskeyCount,
    DateTimeOffset? BlockedAt, DateTimeOffset? LockedOutUntil);

public record AccountPage(IReadOnlyList<AccountSummary> Items, int Page, int PageSize, int Total);

public interface IAdministrationStore
{
    Task<AccountPage> SearchAsync(string search, int page, int pageSize);

    /// <summary>LockedOutUntil ist nur gesetzt, solange die automatische Sperre läuft.</summary>
    Task<AccountDetails?> FindAsync(string accountId);

    /// <summary>Administrator, bestätigt und nicht gesperrt.</summary>
    Task<bool> IsActiveAdministratorAsync(string accountId);

    Task<bool> HasAdministratorAsync();

    /// <summary>
    /// Führt eine Änderung an Rollen oder Sperren exklusiv aus, in einer Transaktion und über alle Instanzen hinweg.
    /// Ist ein Zielkonto angegeben, wird es zusätzlich gegen Anmeldeversuche gesperrt und neu geladen.
    /// </summary>
    Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action);

    Task GrantAdministratorAsync(string accountId);

    Task RevokeAdministratorAsync(string accountId);

    /// <summary>Setzt die administrative Sperre und beendet Sitzungen.</summary>
    Task BlockAsync(string accountId);

    /// <summary>Hebt administrative und automatische Sperre auf.</summary>
    Task UnblockAsync(string accountId);

    /// <summary>actorId null: durch die Anwendung selbst. Gehört in dieselbe Transaktion wie die Änderung.</summary>
    Task RecordAsync(string? actorId, string targetId, AdminAction action);
}
```
- [x] **Step 2: `AccountRef` erweitern** (`IAccountDirectory.cs`)
```csharp
public record AccountRef(string Id, string Email, Language Language, bool Confirmed, bool TwoFactorEnabled = false,
    bool Blocked = false);
```
In `Tests/Application.Tests/Fakes.cs` in `FakeAccounts` ergänzen:
```csharp
    public void SetBlocked(string id) => _accounts[id] = _accounts[id] with { Blocked = true };
```
- [x] **Step 3: Failing Tests** – `BlockedSignInTests.cs`
```csharp
using App.Application.Features.Passkeys;
using App.Application.Features.Session;

namespace App.Application.Tests;

public class BlockedSignInTests
{
    private const string Email = "gesperrt@example.test";
    private const string Password = "ein-langes-passwort";

    private static FakeAccounts Blocked(bool confirmed = true)
    {
        var accounts = new FakeAccounts();
        accounts.Add(Email, Password, confirmed);
        accounts.SetBlocked(Email);
        return accounts;
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Password_OfBlockedAccount_LooksLikeWrongCredentials(bool confirmed, bool twoFactor)
    {
        var accounts = Blocked(confirmed);
        accounts.SetTwoFactor(Email, twoFactor);

        var outcome = await SignInWithPasswordHandler.Handle(
            new(Email, Password), accounts, accounts, new RecordingOutbox());

        await Assert.That(outcome is SignInDenied).IsTrue();
    }

    [Test]
    public async Task SecondFactor_OfBlockedAccount_IsRefused()
    {
        var accounts = Blocked();
        accounts.SetTwoFactor(Email, true);
        var factor = new FakeSecondFactor(accounts);

        var passed = await SignInWithSecondFactorHandler.Handle(
            new(Email, FakeSecondFactor.Code, false), accounts, accounts, factor, new RecordingOutbox());

        await Assert.That(passed).IsFalse();
        await Assert.That(factor.CodeChecks).IsEqualTo(0);
    }

    [Test]
    public async Task Passkey_OfBlockedAccount_IsRefused()
    {
        var accounts = Blocked();
        var passkeys = new FakePasskeys { AssertionAccount = Email };

        var accountId = await SignInWithPasskeyHandler.Handle(new("gueltig"), accounts, passkeys);

        await Assert.That(accountId).IsNull();
    }
}
```
`FakeAdministration.cs`
```csharp
using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Tests;

internal sealed class FakeAdministration : IAdministrationStore
{
    public sealed class Account
    {
        public bool Confirmed = true;
        public bool IsAdministrator;
        public bool Blocked;
        public bool TwoFactor;
        public bool LockedOut;
    }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _inside;

    public Dictionary<string, Account> Accounts { get; } = [];
    public List<(string? Actor, string Target, AdminAction Action)> Records { get; } = [];
    public (string Search, int Page, int PageSize) LastSearch { get; private set; }

    public Account Add(string id, Action<Account>? configure = null)
    {
        var account = new Account();
        configure?.Invoke(account);
        return Accounts[id] = account;
    }

    public Task<AccountPage> SearchAsync(string search, int page, int pageSize)
    {
        LastSearch = (search, page, pageSize);
        return Task.FromResult(new AccountPage([], page, pageSize, 0));
    }

    public Task<AccountDetails?> FindAsync(string id) => Task.FromResult(
        !Accounts.TryGetValue(id, out var a) ? null : new AccountDetails(id, id, null, a.Confirmed,
            AccountRoles.For(a.IsAdministrator), a.TwoFactor, 0,
            a.Blocked ? DateTimeOffset.UnixEpoch : null, a.LockedOut ? DateTimeOffset.MaxValue : null));

    public async Task<bool> IsActiveAdministratorAsync(string id)
    {
        await Task.Yield();
        return Accounts.TryGetValue(id, out var a) && a is { IsAdministrator: true, Confirmed: true, Blocked: false };
    }

    public Task<bool> HasAdministratorAsync() => Task.FromResult(Accounts.Values.Any(a => a.IsAdministrator));

    public async Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action)
    {
        await _gate.WaitAsync();
        _inside = true;
        try { return await action(); }
        finally { _inside = false; _gate.Release(); }
    }

    // Änderungen ohne Sperre sind ein Fehler im Handler.
    private Account Change(string id) => _inside
        ? Accounts[id]
        : throw new InvalidOperationException("Änderung außerhalb von ExclusiveAsync.");

    public Task GrantAdministratorAsync(string id) { Change(id).IsAdministrator = true; return Task.CompletedTask; }
    public Task RevokeAdministratorAsync(string id) { Change(id).IsAdministrator = false; return Task.CompletedTask; }
    public Task BlockAsync(string id) { Change(id).Blocked = true; return Task.CompletedTask; }

    public Task UnblockAsync(string id)
    {
        var account = Change(id);
        account.Blocked = account.LockedOut = false;
        return Task.CompletedTask;
    }

    public Task RecordAsync(string? actorId, string targetId, AdminAction action)
    {
        if (!_inside) throw new InvalidOperationException("Protokoll außerhalb von ExclusiveAsync.");
        Records.Add((actorId, targetId, action));
        return Task.CompletedTask;
    }
}
```
`AdministrationTests.cs`
```csharp
using App.Application.Abstractions;
using App.Application.Features.Administration;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class AdministrationTests
{
    private const string Admin = "admin@example.test";
    private const string Target = "ziel@example.test";

    private readonly FakeAccounts _accounts = new();
    private readonly FakeAdministration _store = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly PublicUrl _url = new(new Uri("https://app.test"));

    public AdministrationTests()
    {
        _accounts.Add(Admin, "ein-langes-passwort", confirmed: true);
        _accounts.Add(Target, "ein-langes-passwort", confirmed: true);
        _store.Add(Admin, a => a.IsAdministrator = true);
        _store.Add(Target);
    }

    private Task<ChangeAccountStatus> ChangeAsync(AdminAction action, string target = Target, string actor = Admin) =>
        ChangeAccountHandler.Handle(new(actor, target, action), _store, _accounts,
            new FakeSecondFactor(_accounts), _outbox, _url);

    [Test]
    [Arguments(AdminAction.GrantAdministrator, AccountMailKind.AdministratorGranted)]
    [Arguments(AdminAction.Block, AccountMailKind.AccountBlocked)]
    public async Task Action_IsRecorded_AndNotifiesTheTarget(AdminAction action, AccountMailKind mail)
    {
        await Assert.That(await ChangeAsync(action)).IsEqualTo(ChangeAccountStatus.Done);

        await Assert.That(_store.Records).IsEquivalentTo([((string?)Admin, Target, action)]);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(mail);
        await Assert.That(_outbox.Sent.Single().To).IsEqualTo(Target);
    }

    [Test]
    [Arguments(AdminAction.RevokeAdministrator, AccountMailKind.AdministratorRevoked)]
    [Arguments(AdminAction.Unblock, AccountMailKind.AccountUnblocked)]
    [Arguments(AdminAction.ResetTwoFactor, AccountMailKind.TwoFactorReset)]
    public async Task ReversingAction_IsRecorded_AndNotifies(AdminAction action, AccountMailKind mail)
    {
        var target = _store.Accounts[Target];
        target.IsAdministrator = target.Blocked = target.TwoFactor = true;
        _accounts.SetTwoFactor(Target, true);

        await Assert.That(await ChangeAsync(action)).IsEqualTo(ChangeAccountStatus.Done);

        await Assert.That(_store.Records.Single().Action).IsEqualTo(action);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(mail);
        if (action == AdminAction.ResetTwoFactor)
            await Assert.That(_accounts.HasTwoFactor(Target)).IsFalse();
    }

    [Test]
    public async Task ActionWithoutEffect_IsNeitherRecordedNorAnnounced()
    {
        await Assert.That(await ChangeAsync(AdminAction.Unblock)).IsEqualTo(ChangeAccountStatus.Done);

        await Assert.That(_store.Records).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task ActionAgainstOneself_IsRefused()
    {
        await Assert.That(await ChangeAsync(AdminAction.Block, target: Admin)).IsEqualTo(ChangeAccountStatus.Self);

        await Assert.That(_store.Accounts[Admin].Blocked).IsFalse();
    }

    [Test]
    public async Task ActorWithoutActiveRole_ChangesNothing()
    {
        _store.Accounts[Admin].Blocked = true;

        await Assert.That(await ChangeAsync(AdminAction.Block)).IsEqualTo(ChangeAccountStatus.NotAdministrator);

        await Assert.That(_store.Accounts[Target].Blocked).IsFalse();
    }

    [Test]
    public async Task UnknownTarget_IsNotFound() =>
        await Assert.That(await ChangeAsync(AdminAction.Block, target: "fehlt")).IsEqualTo(ChangeAccountStatus.NotFound);

    [Test]
    public async Task TwoAdministrators_RevokingEachOther_LeaveOne()
    {
        _store.Accounts[Target].IsAdministrator = true;

        var results = await Task.WhenAll(
            ChangeAsync(AdminAction.RevokeAdministrator, Target, Admin),
            ChangeAsync(AdminAction.RevokeAdministrator, Admin, Target));

        await Assert.That(results.Order()).IsEquivalentTo(
            [ChangeAccountStatus.Done, ChangeAccountStatus.NotAdministrator]);
        await Assert.That(_store.Accounts.Values.Count(a => a.IsAdministrator)).IsEqualTo(1);
    }

    [Test]
    public async Task ResendingConfirmation_SendsALink()
    {
        _store.Accounts[Target].Confirmed = false;

        await Assert.That(await ChangeAsync(AdminAction.ResendConfirmation)).IsEqualTo(ChangeAccountStatus.Done);

        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.Confirmation);
        await Assert.That(_outbox.Sent.Single().Link).Contains("/confirm-email?");
    }

    [Test]
    public async Task Search_UsesFixedPageSize_AndSanitizesInput()
    {
        await SearchAccountsHandler.Handle(new("  max  ", -3), _store);
        await Assert.That(_store.LastSearch).IsEqualTo(("max", 1, 20));

        await SearchAccountsHandler.Handle(new(new string('a', 400), int.MaxValue), _store);
        await Assert.That(_store.LastSearch.Search.Length).IsEqualTo(254);
        await Assert.That(_store.LastSearch.Page).IsEqualTo(100_000);
    }

    private Task EnsureAsync(string? configured) => EnsureInitialAdministratorHandler.Handle(
        new(), InitialAdministrator.From(configured), _accounts, _store);

    [Test]
    public async Task ConfiguredConfirmedAccount_BecomesFirstAdministrator()
    {
        _store.Accounts[Admin].IsAdministrator = false;

        await EnsureAsync(Target);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsTrue();
        await Assert.That(_store.Records)
            .IsEquivalentTo([((string?)null, Target, AdminAction.GrantAdministrator)]);
    }

    [Test]
    public async Task WithExistingAdministrator_ConfigurationHasNoEffect()
    {
        await EnsureAsync(Target);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsFalse();
    }

    [Test]
    public async Task UnconfirmedOrMissingAccount_GetsNothing()
    {
        _store.Accounts[Admin].IsAdministrator = false;
        _accounts.Add("offen@example.test", "ein-langes-passwort", confirmed: false);
        _store.Add("offen@example.test", a => a.Confirmed = false);

        await EnsureAsync("offen@example.test");
        await EnsureAsync("niemand@example.test");
        await EnsureAsync(null);

        await Assert.That(_store.Records).IsEmpty();
    }

    [Test]
    public void InvalidConfiguration_FailsLoudly() =>
        Assert.Throws<InvalidOperationException>(() => InitialAdministrator.From("kein-at-zeichen"));
}
```
- [x] **Step 4:** `dotnet test --project Tests/Application.Tests` → FAIL.
- [x] **Step 5: Anmeldung** – drei Änderungen.

`SignInWithPassword.cs`, direkt nach der `PasswordGate`-Prüfung:
```csharp
        // Nach dem Passwort und ohne eigene Meldung: Die Sperre ist von außen nicht erkennbar.
        if (account.Blocked) return new SignInDenied();
```
`SignInWithSecondFactor.cs`: Muster ändern zu `is not { Confirmed: true, TwoFactorEnabled: true, Blocked: false } account`.

`SignInWithPasskey.cs`: letzte Zeile ändern zu
```csharp
        return await accounts.FindByIdAsync(accountId) is { Confirmed: true, Blocked: false } ? accountId : null;
```
- [x] **Step 6: Use Cases**

`SearchAccounts.cs`
```csharp
using App.Application.Abstractions;

namespace App.Application.Features.Administration;

public record SearchAccounts(string? Search, int? Page);

public static class SearchAccountsHandler
{
    private const int PageSize = 20;
    private const int MaxPage = 100_000; // schützt vor Überlauf beim Überspringen

    public static Task<AccountPage> Handle(SearchAccounts query, IAdministrationStore store)
    {
        var search = query.Search?.Trim() ?? "";
        if (search.Length > 254) search = search[..254];
        return store.SearchAsync(search, Math.Clamp(query.Page ?? 1, 1, MaxPage), PageSize);
    }
}

public record GetAccountDetails(string AccountId);

public static class GetAccountDetailsHandler
{
    public static Task<AccountDetails?> Handle(GetAccountDetails query, IAdministrationStore store) =>
        store.FindAsync(query.AccountId);
}
```
`ChangeAccount.cs`
```csharp
using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Features.Administration;

/// <summary>ActorId stammt aus der Sitzung, nie aus der Anfrage.</summary>
public record ChangeAccount(string ActorId, string TargetId, AdminAction Action);

public enum ChangeAccountStatus { Done, NotFound, NotAdministrator, Self, Unconfirmed, NotApplicable }

public static class ChangeAccountHandler
{
    public static async Task<ChangeAccountStatus> Handle(ChangeAccount command, IAdministrationStore store,
        IAccountDirectory accounts, ISecondFactorService factor, IMailOutbox outbox, PublicUrl url)
    {
        var (status, applied) = await store.ExclusiveAsync(command.TargetId, () => ApplyAsync(command, store, factor));
        if (!applied) return status;

        // Erst nach der Transaktion: Eine zurückgerollte Änderung darf nicht angekündigt werden.
        var account = await accounts.FindByIdAsync(command.TargetId)
            ?? throw new InvalidOperationException("Konto nicht gefunden.");
        if (command.Action == AdminAction.ResendConfirmation)
            await ConfirmationMail.QueueAsync(account, accounts, outbox, url);
        else
            await outbox.QueueAsync(new(MailFor(command.Action), account.Email, account.Language.Code, null));
        return status;
    }

    private static async Task<(ChangeAccountStatus, bool Applied)> ApplyAsync(
        ChangeAccount command, IAdministrationStore store, ISecondFactorService factor)
    {
        // Innerhalb der Sperre erneut: Der Handelnde kann seine Rolle gerade verloren haben.
        if (!await store.IsActiveAdministratorAsync(command.ActorId))
            return (ChangeAccountStatus.NotAdministrator, false);
        if (await store.FindAsync(command.TargetId) is not { } target)
            return (ChangeAccountStatus.NotFound, false);

        var decision = AdministrationRules.Decide(command.Action,
            new(target.Confirmed, target.Roles.Contains(AccountRoles.Administrator), target.BlockedAt is not null,
                target.TwoFactorEnabled, target.LockedOutUntil is not null),
            self: command.ActorId == command.TargetId);
        switch (decision)
        {
            case AdminDecision.Unchanged: return (ChangeAccountStatus.Done, false);
            case AdminDecision.Self: return (ChangeAccountStatus.Self, false);
            case AdminDecision.Unconfirmed: return (ChangeAccountStatus.Unconfirmed, false);
            case AdminDecision.NotApplicable: return (ChangeAccountStatus.NotApplicable, false);
            case AdminDecision.Apply: break;
            default: throw new InvalidOperationException($"Unbekannte Entscheidung {decision}.");
        }

        await (command.Action switch
        {
            AdminAction.GrantAdministrator => store.GrantAdministratorAsync(command.TargetId),
            AdminAction.RevokeAdministrator => store.RevokeAdministratorAsync(command.TargetId),
            AdminAction.Block => store.BlockAsync(command.TargetId),
            AdminAction.Unblock => store.UnblockAsync(command.TargetId),
            AdminAction.ResetTwoFactor => factor.DisableAsync(command.TargetId), // ändert den Security Stamp
            AdminAction.ResendConfirmation => Task.CompletedTask,
            _ => throw new InvalidOperationException($"Unbekannte Aktion {command.Action}."),
        });
        await store.RecordAsync(command.ActorId, command.TargetId, command.Action);
        return (ChangeAccountStatus.Done, true);
    }

    private static AccountMailKind MailFor(AdminAction action) => action switch
    {
        AdminAction.GrantAdministrator => AccountMailKind.AdministratorGranted,
        AdminAction.RevokeAdministrator => AccountMailKind.AdministratorRevoked,
        AdminAction.Block => AccountMailKind.AccountBlocked,
        AdminAction.Unblock => AccountMailKind.AccountUnblocked,
        AdminAction.ResetTwoFactor => AccountMailKind.TwoFactorReset,
        _ => throw new InvalidOperationException($"Keine Nachricht für {action}."),
    };
}
```
`InitialAdministrator.cs`
```csharp
using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Administration;

/// <summary>Aus Admin:InitialEmail. Es gibt kein Standardpasswort: Das Konto registriert sich selbst.</summary>
public sealed record InitialAdministrator(EmailAddress? Email)
{
    public static InitialAdministrator From(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return new((EmailAddress?)null);
        return EmailAddress.TryCreate(configured, out var email)
            ? new(email)
            : throw new InvalidOperationException("Admin:InitialEmail ist keine gültige Adresse.");
    }
}

public record EnsureInitialAdministrator;

public static class EnsureInitialAdministratorHandler
{
    public static async Task Handle(EnsureInitialAdministrator command, InitialAdministrator configured,
        IAccountDirectory accounts, IAdministrationStore store)
    {
        if (configured.Email is not { } email
            || await accounts.FindByEmailAsync(email) is not { Confirmed: true, Blocked: false } account)
            return;

        await store.ExclusiveAsync(account.Id, async () =>
        {
            if (await store.HasAdministratorAsync()) return false;
            await store.GrantAdministratorAsync(account.Id);
            await store.RecordAsync(null, account.Id, AdminAction.GrantAdministrator);
            return true;
        });
    }
}
```
- [x] **Step 7: Nachrichten** – `AccountMailKind` um `AdministratorGranted, AdministratorRevoked, AccountBlocked, AccountUnblocked, TwoFactorReset` erweitern; in `MailTexts` vor dem `_`-Zweig:
```csharp
        (AccountMailKind.AdministratorGranted, "en") => ("You are now an administrator",
            "Your account was given the administrator role. To use the administration, sign in with a passkey or with two-factor authentication. If you did not expect this, contact another administrator."),
        (AccountMailKind.AdministratorGranted, _) => ("Du bist jetzt Administrator",
            "Deinem Konto wurde die Rolle Administrator gegeben. Für die Administration meldest du dich mit Passkey oder mit Zwei-Faktor-Authentifizierung an. Hast du das nicht erwartet, wende dich an eine andere Person mit Administratorrolle."),
        (AccountMailKind.AdministratorRevoked, "en") => ("Administrator role removed",
            "The administrator role was removed from your account."),
        (AccountMailKind.AdministratorRevoked, _) => ("Administratorrolle entzogen",
            "Deinem Konto wurde die Rolle Administrator entzogen."),
        (AccountMailKind.AccountBlocked, "en") => ("Your account was blocked",
            "An administrator blocked your account. You cannot sign in until it is unblocked."),
        (AccountMailKind.AccountBlocked, _) => ("Dein Konto wurde gesperrt",
            "Dein Konto wurde durch die Administration gesperrt. Bis zur Entsperrung kannst du dich nicht anmelden."),
        (AccountMailKind.AccountUnblocked, "en") => ("Your account was unblocked",
            "An administrator unblocked your account. You can sign in again."),
        (AccountMailKind.AccountUnblocked, _) => ("Dein Konto wurde entsperrt",
            "Dein Konto wurde durch die Administration entsperrt. Du kannst dich wieder anmelden."),
        (AccountMailKind.TwoFactorReset, "en") => ("Two-factor authentication was reset",
            "An administrator reset two-factor authentication for your account. Set it up again after signing in. If you did not ask for this, reset your password."),
        (AccountMailKind.TwoFactorReset, _) => ("Zwei-Faktor-Authentifizierung zurückgesetzt",
            "Die Zwei-Faktor-Authentifizierung deines Kontos wurde durch die Administration zurückgesetzt. Richte sie nach der Anmeldung neu ein. Hast du das nicht veranlasst, setze dein Passwort zurück."),
```
- [x] **Step 8:** `dotnet test --project Tests/Application.Tests` → PASS. `dotnet build App.slnx` → 0 Warnungen.
- [x] **Step 9:** `git add src/Application Tests/Application.Tests && git commit -m "feat(application): add administration use cases and blocked sign-in"`

---

### Task 3: Persistenz, Sitzungsprüfung, Rollen im Profil

**Files:**
- Create: `src/Infrastructure/Identity/{AdministrationStore,AdminAuditEntry,AccountSignInManager}.cs`, Migration `AddAdministration`
- Modify: `src/Infrastructure/Identity/{ApplicationUser,AppDbContext,AccountDirectory,ProfileStore}.cs`, `src/Infrastructure/DependencyInjection.cs`, `src/Application/Abstractions/IProfileStore.cs`, `Tests/Application.Tests/FakeSecondFactor.cs` (enthält `FakeProfiles`)
- Test: `Tests/Infrastructure.Tests/BlockedSessionTests.cs`

**Interfaces:**
- Consumes: `IAdministrationStore` (Task 2).
- Produces: `Profile(string Email, string? DisplayName, string Language, string Theme, IReadOnlyList<string> Roles)`.

- [x] **Step 1: Failing Test** – `BlockedSessionTests.cs`
```csharp
using System.Security.Claims;
using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace App.Infrastructure.Tests;

public class BlockedSessionTests
{
    // Ohne diese Prüfung bliebe eine Sitzung bestehen, die während der Sperrung ein neues Cookie erhält.
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task SessionRevalidation_RejectsBlockedAccounts_EvenWithCurrentStamp(bool blocked, bool survives)
    {
        var user = new ApplicationUser
        {
            Id = "1", SecurityStamp = "s", BlockedAt = blocked ? DateTimeOffset.UnixEpoch : null,
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IUserStore<ApplicationUser>>(new StampStore(user));
        services.AddAccountIdentity();
        services.AddAccountSessions(new ConfigurationBuilder().Build());
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Options.ClaimsIdentity;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(options.UserIdClaimType, "1"), new Claim(options.SecurityStampClaimType, "s")],
            IdentityConstants.ApplicationScheme));

        var valid = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>()
            .ValidateSecurityStampAsync(principal);

        await Assert.That(valid is not null).IsEqualTo(survives);
    }

    private sealed class StampStore(ApplicationUser user) : IUserSecurityStampStore<ApplicationUser>
    {
        public Task<ApplicationUser?> FindByIdAsync(string id, CancellationToken ct) => Task.FromResult<ApplicationUser?>(user);
        public Task<string> GetUserIdAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.Id);
        public Task<string?> GetSecurityStampAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.SecurityStamp);
        public Task SetSecurityStampAsync(ApplicationUser u, string s, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(ApplicationUser u, string? n, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(ApplicationUser u, string? n, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<ApplicationUser?> FindByNameAsync(string n, CancellationToken ct) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
```
- [x] **Step 2:** In `ApplicationUser` ergänzen (nur das Feld, damit der Test kompiliert):
```csharp
    /// <summary>Administrative Sperre. Bewusst getrennt von LockoutEnd, damit sie den Passwort-Reset übersteht.</summary>
    public DateTimeOffset? BlockedAt { get; set; }
```
`dotnet test --project Tests/Infrastructure.Tests` → der Fall `blocked` FAIL.
- [x] **Step 3:** `AccountSignInManager.cs`
```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Identity;

public sealed class AccountSignInManager(UserManager<ApplicationUser> users, IHttpContextAccessor accessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claims, IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(users, accessor, claims, options, logger, schemes, confirmation)
{
    public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal) =>
        await base.ValidateSecurityStampAsync(principal) is { BlockedAt: null } user ? user : null;
}
```
In `DependencyInjection.AddAccountIdentity`: `.AddSignInManager();` → `.AddSignInManager<AccountSignInManager>();`
`dotnet test --project Tests/Infrastructure.Tests` → PASS.
- [x] **Step 4: Datenmodell** – `AdminAuditEntry.cs`
```csharp
namespace App.Infrastructure.Identity;

/// <summary>Nur anfügen. ActorId null: durch die Anwendung selbst (erster Administrator).</summary>
public sealed class AdminAuditEntry
{
    public long Id { get; set; }
    public string? ActorId { get; set; }
    public required string TargetId { get; set; }
    public required string Action { get; set; }
    public DateTimeOffset At { get; set; }
}
```
In `AppDbContext`:
```csharp
    /// <summary>Feste ID der einzigen gespeicherten Rolle.</summary>
    private const string AdministratorRoleId = "7b0f3c52-1f2e-4a8d-9c41-5d6e8a2b9f10";

    public DbSet<AdminAuditEntry> AdminAudit => Set<AdminAuditEntry>();
```
und in `OnModelCreating`:
```csharp
        builder.Entity<IdentityRole>().HasData(new IdentityRole
        {
            Id = AdministratorRoleId,
            Name = AccountRoles.Administrator,
            NormalizedName = AccountRoles.Administrator.ToUpperInvariant(),
            ConcurrencyStamp = AdministratorRoleId, // fest, sonst sieht EF bei jedem Lauf eine Modelländerung
        });
        builder.Entity<AdminAuditEntry>(entity =>
        {
            entity.ToTable("AdminAudit");
            entity.Property(e => e.Action).HasMaxLength(40);
            entity.HasIndex(e => e.At);
        });
```
(`using App.Domain.Accounts;`, `using Microsoft.AspNetCore.Identity;`)

`AccountDirectory.ToRef`:
```csharp
        new(user.Id, user.Email!, Language.From(user.Language), user.EmailConfirmed, user.TwoFactorEnabled,
            user.BlockedAt is not null);
```
- [x] **Step 5: Migration**
```bash
ASPNETCORE_ENVIRONMENT=Development dotnet ef migrations add AddAdministration --project src/Infrastructure --startup-project src/Api --output-dir Migrations
```
Erwartet: nur `AddColumn BlockedAt`, `CreateTable AdminAudit` mit Index und `InsertData AspNetRoles`. Andernfalls anhalten und Ursache klären.
- [x] **Step 6:** `AdministrationStore.cs`
```csharp
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class AdministrationStore(UserManager<ApplicationUser> users, AppDbContext database, TimeProvider time)
    : IAdministrationStore
{
    // Eine Sperre für alle Änderungen an Rollen und Sperren; sie endet mit der Transaktion.
    private const long AdministrationLock = 0x41444D494E;

    private IQueryable<string> AdministratorIds()
    {
        var name = AccountRoles.Administrator.ToUpperInvariant();
        return from membership in database.UserRoles
               join role in database.Roles on membership.RoleId equals role.Id
               where role.NormalizedName == name
               select membership.UserId;
    }

    public async Task<AccountPage> SearchAsync(string search, int page, int pageSize)
    {
        var query = database.Users.AsNoTracking();
        if (search.Length > 0)
        {
            // % und _ sind Suchtext, keine Platzhalter.
            var pattern = $"%{search.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
            query = query.Where(u => EF.Functions.ILike(u.Email!, pattern, @"\")
                || (u.DisplayName != null && EF.Functions.ILike(u.DisplayName, pattern, @"\")));
        }

        var total = await query.CountAsync();
        var administrators = AdministratorIds();
        var rows = await query.OrderBy(u => u.NormalizedEmail).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new
            {
                u.Id, u.Email, u.DisplayName, u.EmailConfirmed, u.TwoFactorEnabled, u.BlockedAt,
                IsAdministrator = administrators.Contains(u.Id),
            })
            .ToListAsync();
        return new([.. rows.Select(r => new AccountSummary(r.Id, r.Email!, r.DisplayName, r.EmailConfirmed,
            AccountRoles.For(r.IsAdministrator), r.TwoFactorEnabled, r.BlockedAt is not null))], page, pageSize, total);
    }

    public async Task<AccountDetails?> FindAsync(string accountId)
    {
        var administrators = AdministratorIds();
        // Projektion statt Entity: liest immer aus der Datenbank und lädt keine Geheimnisse.
        var row = await database.Users.AsNoTracking().Where(u => u.Id == accountId)
            .Select(u => new
            {
                u.Id, u.Email, u.DisplayName, u.EmailConfirmed, u.TwoFactorEnabled, u.BlockedAt, u.LockoutEnd,
                IsAdministrator = administrators.Contains(u.Id),
                Passkeys = database.Set<IdentityUserPasskey<string>>().Count(p => p.UserId == u.Id),
            })
            .SingleOrDefaultAsync();
        return row is null ? null : new(row.Id, row.Email!, row.DisplayName, row.EmailConfirmed,
            AccountRoles.For(row.IsAdministrator), row.TwoFactorEnabled, row.Passkeys, row.BlockedAt,
            row.LockoutEnd > time.GetUtcNow() ? row.LockoutEnd : null);
    }

    public Task<bool> IsActiveAdministratorAsync(string accountId)
    {
        var administrators = AdministratorIds();
        return database.Users.AsNoTracking().AnyAsync(u =>
            u.Id == accountId && u.EmailConfirmed && u.BlockedAt == null && administrators.Contains(u.Id));
    }

    public Task<bool> HasAdministratorAsync() => AdministratorIds().AnyAsync();

    public async Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdministrationLock})");
        if (targetId is not null)
        {
            // Dieselbe Zeilensperre wie bei Anmeldeversuchen.
            await database.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "AspNetUsers" WHERE "Id" = {targetId} FOR UPDATE""");
            if (await users.FindByIdAsync(targetId) is { } target)
                await database.Entry(target).ReloadAsync();
        }
        var result = await action();
        await transaction.CommitAsync();
        return result;
    }

    public async Task GrantAdministratorAsync(string accountId) =>
        Ensure(await users.AddToRoleAsync(await RequireAsync(accountId), AccountRoles.Administrator));

    public async Task RevokeAdministratorAsync(string accountId) =>
        Ensure(await users.RemoveFromRoleAsync(await RequireAsync(accountId), AccountRoles.Administrator));

    public async Task BlockAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        user.BlockedAt = time.GetUtcNow();
        Ensure(await users.UpdateSecurityStampAsync(user)); // speichert auch BlockedAt
    }

    public async Task UnblockAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        user.BlockedAt = null;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        Ensure(await users.UpdateAsync(user));
    }

    public async Task RecordAsync(string? actorId, string targetId, AdminAction action)
    {
        database.AdminAudit.Add(new()
        {
            ActorId = actorId, TargetId = targetId, Action = action.ToString(), At = time.GetUtcNow(),
        });
        await database.SaveChangesAsync();
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Administrative Änderung fehlgeschlagen: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }
}
```
Registrierung in `AddInfrastructure`: `builder.Services.AddScoped<IAdministrationStore, AdministrationStore>();`

Kein `AddRoles`: `ProtectedUserStore` basiert auf `UserStore<…, IdentityRole, …>` und kann Rollen speichern, ohne dass Rollen-Claims ins Cookie gelangen. `[Authorize(Roles = …)]` lässt dadurch niemanden durch.
- [x] **Step 7: Rollen im Profil** – `IProfileStore.cs`:
```csharp
public record Profile(string Email, string? DisplayName, string Language, string Theme, IReadOnlyList<string> Roles);
```
`ProfileStore.GetAsync`:
```csharp
        var user = await RequireAsync(accountId);
        return new(user.Email!, user.DisplayName, user.Language, user.Theme.ToString().ToLowerInvariant(),
            AccountRoles.For(await users.IsInRoleAsync(user, AccountRoles.Administrator)));
```
`FakeProfiles.GetAsync`: `new Profile(accountId, Name, Preferences.Language, Preferences.Theme, ["User"])`.
- [x] **Step 8:** `dotnet build App.slnx` (0 Warnungen), `dotnet test --solution App.slnx` → alle grün.
- [x] **Step 9:** `git add src Tests && git commit -m "feat(infrastructure): persist roles, account blocks and admin audit"`

---

### Task 4: Admin-API, erster Administrator, Scenarios

**Files:**
- Create: `src/Api/Security/AdminAccess.cs`, `src/Api/Endpoints/AdminEndpoints.cs`, `Tests/Api.Tests/AdminAccessTests.cs`, `Tests/Specs/Features/{Rollen,AdminZugriff,Benutzerverwaltung,AdminAktionen}.feature`, `Tests/Specs/Support/AdminFixture.cs`, `Tests/Specs/Steps/AdminSteps.cs`
- Modify: `src/Api/Program.cs`, `src/Api/Endpoints/{RegistrationEndpoints,RecoveryEndpoints}.cs`, `src/AppHost/AppHost.cs`, `Tests/Specs/Support/AppUnderTest.cs`, `Tests/Api.Tests/SecureByDefaultTests.cs`

**Interfaces:**
- Consumes: Tasks 2 und 3.
- Produces (alle unter `/api/admin/users`): `POST /search {search?, page?}` → `AccountPage`; `GET /{id}` → `AccountDetails`; `PUT|DELETE /{id}/administrator`; `POST /{id}/block|unblock|reset-two-factor|resend-confirmation`. Antworten: 204; 404; 409 mit `code` `admin.self|admin.unconfirmed|admin.not_applicable`; 403 mit `code` `admin.strong_authentication_required` oder `auth.reauthentication_required`, sonst 403 ohne Daten.

- [x] **Step 1: Failing API-Tests** – `AdminAccessTests.cs`
```csharp
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Api.Tests;

public class AdminAccessTests
{
    private static WebApplicationFactory<Program> Factory(bool signedIn, bool administrator, SignInMethod method,
        TimeSpan age) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ISessionService>(new FixedSession(method, age));
            services.AddSingleton<IAdministrationStore>(new FixedRole(administrator));
            if (!signedIn) return;
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, SignedIn>("Test", null);
            services.PostConfigure<AuthenticationOptions>(o =>
                o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = o.DefaultForbidScheme = "Test");
        }));

    private static async Task<(HttpStatusCode Status, string Body)> SendAsync(
        WebApplicationFactory<Program> factory, string method, string path)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var tokenResponse = await client.GetAsync("/api/auth/antiforgery");
        var token = Uri.UnescapeDataString(tokenResponse.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..]);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET")
            request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        request.Headers.Add("X-XSRF-TOKEN", token);
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private const string Base = "/api/admin/users";

    public static IEnumerable<Func<(string, string)>> AllRoutes() =>
    [
        () => ("POST", $"{Base}/search"), () => ("GET", $"{Base}/abc"),
        () => ("PUT", $"{Base}/abc/administrator"), () => ("DELETE", $"{Base}/abc/administrator"),
        () => ("POST", $"{Base}/abc/block"), () => ("POST", $"{Base}/abc/unblock"),
        () => ("POST", $"{Base}/abc/reset-two-factor"), () => ("POST", $"{Base}/abc/resend-confirmation"),
    ];

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task WithoutSession_IsUnauthorized(string method, string path)
    {
        await using var factory = Factory(signedIn: false, true, SignInMethod.Passkey, TimeSpan.Zero);

        await Assert.That((await SendAsync(factory, method, path)).Status).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task WithoutRole_IsForbidden_WithoutAnyContent(string method, string path)
    {
        await using var factory = Factory(true, administrator: false, SignInMethod.Passkey, TimeSpan.Zero);

        var (status, body) = await SendAsync(factory, method, path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).IsEmpty();
    }

    [Test]
    [MethodDataSource(nameof(AllRoutes))]
    public async Task AdministratorWithPasswordOnly_IsToldToSignInStrongly(string method, string path)
    {
        await using var factory = Factory(true, true, SignInMethod.Password, TimeSpan.Zero);

        var (status, body) = await SendAsync(factory, method, path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).Contains("admin.strong_authentication_required");
    }

    [Test]
    [Arguments("PUT", "/abc/administrator")]
    [Arguments("DELETE", "/abc/administrator")]
    [Arguments("POST", "/abc/block")]
    [Arguments("POST", "/abc/unblock")]
    [Arguments("POST", "/abc/reset-two-factor")]
    public async Task AdminAction_WithOldSignIn_RequiresReauthentication(string method, string path)
    {
        await using var factory = Factory(true, true, SignInMethod.Passkey, TimeSpan.FromSeconds(301));

        var (status, body) = await SendAsync(factory, method, Base + path);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body).Contains("auth.reauthentication_required");
    }

    // Kein Endpoint unter /api/admin darf nur mit "angemeldet" geschützt sein.
    [Test]
    public async Task EveryAdminEndpoint_CarriesTheAdminPolicy()
    {
        await using var factory = Factory(false, false, SignInMethod.Password, TimeSpan.Zero);
        using var client = factory.CreateClient();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/admin", StringComparison.Ordinal))
            .ToList();

        await Assert.That(endpoints.Count).IsEqualTo(8);
        await Assert.That(endpoints.All(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(a => a.Policy == "AdministratorWithStrongSignIn"))).IsTrue();
    }

    private sealed class FixedSession(SignInMethod method, TimeSpan age) : ISessionService
    {
        public Task<SessionInfo?> CurrentAsync() =>
            Task.FromResult<SessionInfo?>(new(method, DateTimeOffset.UtcNow - age));

        public Task StartAsync(string accountId, SignInMethod signInMethod) => throw new NotSupportedException();
        public Task RefreshAsync(string accountId) => throw new NotSupportedException();
        public Task EndAsync() => throw new NotSupportedException();
        public Task StartPendingSecondFactorAsync(string accountId) => throw new NotSupportedException();
        public Task<string?> PendingAccountIdAsync() => throw new NotSupportedException();
        public Task EndPendingAsync() => throw new NotSupportedException();
    }

    private sealed class FixedRole(bool administrator) : IAdministrationStore
    {
        public Task<bool> IsActiveAdministratorAsync(string accountId) => Task.FromResult(administrator);
        public Task<AccountPage> SearchAsync(string search, int page, int pageSize) => throw new NotSupportedException();
        public Task<AccountDetails?> FindAsync(string accountId) => throw new NotSupportedException();
        public Task<bool> HasAdministratorAsync() => throw new NotSupportedException();
        public Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action) => throw new NotSupportedException();
        public Task GrantAdministratorAsync(string accountId) => throw new NotSupportedException();
        public Task RevokeAdministratorAsync(string accountId) => throw new NotSupportedException();
        public Task BlockAsync(string accountId) => throw new NotSupportedException();
        public Task UnblockAsync(string accountId) => throw new NotSupportedException();
        public Task RecordAsync(string? actorId, string targetId, AdminAction action) => throw new NotSupportedException();
    }

    private sealed class SignedIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "id-1")], "Test");
            return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), "Test")));
        }
    }
}
```
In `SecureByDefaultTests` die Liste ergänzen:
```csharp
            "/api/admin/users/search", "/api/admin/users/{id}",
            "/api/admin/users/{id}/administrator", "/api/admin/users/{id}/administrator",
            "/api/admin/users/{id}/block", "/api/admin/users/{id}/unblock",
            "/api/admin/users/{id}/reset-two-factor", "/api/admin/users/{id}/resend-confirmation",
```
- [x] **Step 2:** `dotnet test --project Tests/Api.Tests` → FAIL.
- [x] **Step 3:** `AdminAccess.cs`
```csharp
using System.Security.Claims;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace App.Api.Security;

public static class AdminAccess
{
    public const string Policy = "AdministratorWithStrongSignIn";
    public const string WeakSignIn = "admin.strong_authentication_required";

    public static IServiceCollection AddAdminAccess(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder().AddPolicy(Policy,
            policy => policy.RequireAuthenticatedUser().AddRequirements(new StrongAdministratorRequirement()));
        services.AddScoped<IAuthorizationHandler, StrongAdministratorHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AdminForbiddenResult>();
        return services;
    }
}

public sealed class StrongAdministratorRequirement : IAuthorizationRequirement;

public sealed class StrongAdministratorHandler(IAdministrationStore store, ISessionService session)
    : AuthorizationHandler<StrongAdministratorRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, StrongAdministratorRequirement requirement)
    {
        // Aus der Datenbank statt aus dem Cookie: Entzug und Sperre wirken sofort.
        if (context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } accountId
            || !await store.IsActiveAdministratorAsync(accountId))
            return;

        if (await session.CurrentAsync() is { } current && SignInStrength.IsStrong(current.Method))
            context.Succeed(requirement);
        else
            context.Fail(new AuthorizationFailureReason(this, AdminAccess.WeakSignIn));
    }
}

/// <summary>Nur Administratoren erfahren, dass ihnen die starke Anmeldung fehlt.</summary>
public sealed class AdminForbiddenResult : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult) =>
        authorizeResult.Forbidden && authorizeResult.AuthorizationFailure?.FailureReasons
            .Any(r => r.Message == AdminAccess.WeakSignIn) == true
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = AdminAccess.WeakSignIn }).ExecuteAsync(context)
            : _default.HandleAsync(next, context, policy, authorizeResult);
}
```
`AdminEndpoints.cs`
```csharp
using System.Security.Claims;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Administration;
using App.Domain.Accounts;
using Wolverine;

namespace App.Api.Endpoints;

public record AccountSearchRequest(string? Search, int? Page);

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/admin/users").RequireAuthorization(AdminAccess.Policy);

        // POST, damit Suchbegriffe (E-Mail-Teile) nicht in Request-Logs landen.
        users.MapPost("/search", async (AccountSearchRequest request, IMessageBus bus, CancellationToken ct) =>
            Results.Ok(await bus.InvokeAsync<AccountPage>(new SearchAccounts(request.Search, request.Page), ct)));

        users.MapGet("/{id}", async (string id, IMessageBus bus, CancellationToken ct) =>
            await bus.InvokeAsync<AccountDetails?>(new GetAccountDetails(id), ct) is { } details
                ? Results.Ok(details)
                : Results.NotFound());

        users.MapPost("/{id}/resend-confirmation",
            (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
                ChangeAsync(user, id, AdminAction.ResendConfirmation, bus, ct));

        var sensitive = users.MapGroup("").AddEndpointFilter<RecentAuthenticationFilter>();
        sensitive.MapPut("/{id}/administrator", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.GrantAdministrator, bus, ct));
        sensitive.MapDelete("/{id}/administrator", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.RevokeAdministrator, bus, ct));
        sensitive.MapPost("/{id}/block", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.Block, bus, ct));
        sensitive.MapPost("/{id}/unblock", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.Unblock, bus, ct));
        sensitive.MapPost("/{id}/reset-two-factor", (string id, ClaimsPrincipal user, IMessageBus bus, CancellationToken ct) =>
            ChangeAsync(user, id, AdminAction.ResetTwoFactor, bus, ct));
    }

    private static async Task<IResult> ChangeAsync(
        ClaimsPrincipal user, string targetId, AdminAction action, IMessageBus bus, CancellationToken ct)
    {
        var status = await bus.InvokeAsync<ChangeAccountStatus>(new ChangeAccount(user.AccountId(), targetId, action), ct);
        return status switch
        {
            ChangeAccountStatus.Done => Results.NoContent(),
            ChangeAccountStatus.NotFound => Results.NotFound(),
            ChangeAccountStatus.NotAdministrator => Results.StatusCode(StatusCodes.Status403Forbidden),
            ChangeAccountStatus.Self => Conflict("admin.self"),
            ChangeAccountStatus.Unconfirmed => Conflict("admin.unconfirmed"),
            ChangeAccountStatus.NotApplicable => Conflict("admin.not_applicable"),
            _ => throw new InvalidOperationException($"Unbekannter Status {status}."),
        };
    }

    private static IResult Conflict(string code) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["code"] = code });
}
```
`Program.cs`:
- `using App.Application.Features.Administration;`
- vor `builder.Host.UseWolverine`: `builder.Services.AddSingleton(InitialAdministrator.From(builder.Configuration["Admin:InitialEmail"]));`
- in `UseWolverine`: `options.CodeGeneration.AlwaysUseServiceLocationFor<IAdministrationStore>();`
- nach der bestehenden Authorization-Konfiguration: `builder.Services.AddAdminAccess();`
- nach `app.MapPasskeys();`: `app.MapAdmin();`
- den Startblock ersetzen:
```csharp
if (!string.IsNullOrEmpty(app.Configuration.GetConnectionString("appdb")))
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    // Migrationen beim Start nur lokal; produktiv gehört das in das Deployment.
    if (app.Environment.IsDevelopment())
        await services.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    // Für den Fall, dass das konfigurierte Konto beim Start schon bestätigt ist.
    await EnsureInitialAdministratorHandler.Handle(new(), services.GetRequiredService<InitialAdministrator>(),
        services.GetRequiredService<IAccountDirectory>(), services.GetRequiredService<IAdministrationStore>());
}
```
In `RegistrationEndpoints` (`/confirm-email`) und `RecoveryEndpoints` (`/reset-password`) – beide bestätigen Konten – zwischen Use Case und Antwort:
```csharp
            if (status == ConfirmEmailStatus.Confirmed)
                await bus.InvokeAsync(new EnsureInitialAdministrator(), ct);
```
bzw.
```csharp
            if (outcome.Status == PasswordResetStatus.Succeeded)
                await bus.InvokeAsync(new EnsureInitialAdministrator(), ct);
```
`AppHost.cs`, bei den optionalen Weitergaben:
```csharp
// Aus User Secrets oder Environment Variable, nie fest im Repository.
if (builder.Configuration["Admin:InitialEmail"] is { } initialAdmin)
    api.WithEnvironment("Admin__InitialEmail", initialAdmin);
```
`dotnet test --project Tests/Api.Tests` → PASS.
- [x] **Step 4: Scenarios**

`Rollen.feature`
```gherkin
Feature: Rollen

  Scenario: Neues Konto erhält Standardrolle
    Given ein neu bestätigtes Konto ohne besondere Rechte
    Then besitzt es nur die Rolle "User"

  Scenario: Ersten Administrator bestimmen
    Given das als erster Administrator konfigurierte Konto wurde bestätigt
    Then besitzt der erste Administrator die Rollen "User" und "Administrator"
    And die Vergabe durch die Anwendung ist protokolliert
```
`AdminZugriff.feature`
```gherkin
Feature: Zugriff auf die Administration

  Scenario: Benutzer ohne Admin-Rolle
    Given ein stark angemeldetes Konto ohne Admin-Rolle
    When es die Kontosuche aufruft
    Then wird der Zugriff ohne Daten verweigert

  Scenario: Administrator ohne starke Anmeldung
    Given ein nur mit Passwort angemeldeter Administrator
    When er die Kontosuche aufruft
    Then wird er zur starken Anmeldung aufgefordert

  Scenario: Entzogene Rolle wirkt auf die laufende Sitzung
    Given zwei angemeldete Administratoren
    When der erste dem zweiten die Rolle entzieht
    Then erhält der zweite sofort keinen Admin-Zugriff mehr
```
`Benutzerverwaltung.feature`
```gherkin
Feature: Benutzerverwaltung

  Scenario: Konto suchen
    Given ein Administrator und 21 Konten mit gemeinsamem Namensteil
    When er nach diesem Namensteil sucht
    Then sieht er 20 Konten auf der ersten und 1 Konto auf der zweiten Seite
    And Platzhalterzeichen in der Suche finden nichts zusätzlich

  Scenario: Kontodetails ansehen
    Given ein Administrator und ein Konto mit 2FA und Passkey
    When er das Konto öffnet
    Then sieht er Status und Rollen, aber keine Geheimnisse
```
`AdminAktionen.feature`
```gherkin
Feature: Administrative Aktionen

  Scenario: Rolle vergeben
    Given ein Administrator und ein bestätigtes Zielkonto
    When er dem Zielkonto die Administratorrolle gibt
    Then besitzt das Zielkonto die Rolle "Administrator"
    And die Aktion "GrantAdministrator" ist mit Akteur und Ziel protokolliert
    And das Zielkonto erhält die Nachricht "Du bist jetzt Administrator"

  Scenario: Konto sperren
    Given ein Administrator und ein angemeldetes Zielkonto mit Passkey
    When er das Zielkonto sperrt
    Then endet die Sitzung des Zielkontos
    And weder Passwort noch Passkey ermöglichen dem Zielkonto eine Anmeldung
    And das Zielkonto erhält die Nachricht "Dein Konto wurde gesperrt"

  Scenario: Sperre übersteht Wiederherstellung
    Given ein Administrator und ein gesperrtes Zielkonto
    When das Passwort des Zielkontos zurückgesetzt wird
    Then bleibt das Zielkonto gesperrt

  Scenario: Konto entsperren
    Given ein Administrator und ein gesperrtes Zielkonto mit automatischer Sperre
    When er das Zielkonto entsperrt
    Then kann sich das Zielkonto wieder mit Passwort anmelden

  Scenario: 2FA zurücksetzen
    Given ein Administrator und ein angemeldetes Zielkonto mit 2FA
    When er die 2FA des Zielkontos zurücksetzt
    Then sind 2FA und Wiederherstellungscodes des Zielkontos entfernt
    And endet die Sitzung des Zielkontos
    And das Zielkonto erhält die Nachricht "Zwei-Faktor-Authentifizierung zurückgesetzt"

  Scenario: Aktion gegen sich selbst
    Given ein angemeldeter Administrator mit 2FA
    When er sich selbst sperren, die Rolle entziehen und die 2FA zurücksetzen will
    Then wird jede dieser Aktionen abgelehnt

  Scenario: Letzter Administrator
    Given 5 Paare angemeldeter Administratoren
    When sich in jedem Paar beide gleichzeitig die Rolle entziehen
    Then bleibt in jedem Paar genau ein Administrator

  Scenario: Bestätigung erneut senden
    Given ein Administrator und ein unbestätigtes Zielkonto
    When er die Bestätigung erneut senden lässt
    Then erhält das Zielkonto eine zweite Bestätigungsnachricht
```
`AppUnderTest`: Argument `$"--Admin:InitialEmail={AdminFixture.InitialAddress}"` ergänzen und `--RateLimit:PermitLimit=1000` auf `10000` erhöhen. Die neuen Scenarios legen rund 60 Konten an; das Limit selbst prüft weiterhin `Tests/Api.Tests/RequestProtectionTests` mit eigener Einstellung.

`AdminFixture.cs`
```csharp
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting.Testing;

namespace App.Specs.Support;

/// <summary>Ein Konto mit eigenem Client und Passkey, also mit starker Anmeldung.</summary>
public sealed class Actor : IDisposable
{
    private const string Origin = "https://localhost:4200";

    public ApiClient Api { get; } = new();
    public SoftwareAuthenticator Device { get; } = new();
    public string Address { get; }
    public string Id { get; set; } = "";

    public Actor(string? address = null) => Address = address ?? AccountFixture.NewAddress();

    public async Task SignInWithPasswordAsync() => (await Api.PostAsync("/api/auth/login",
        new { email = Address, password = AccountFixture.Password })).EnsureSuccessStatusCode();

    public async Task AddPasskeyAsync()
    {
        var options = await Api.PostAsync("/api/auth/passkeys/creation-options", new { });
        options.EnsureSuccessStatusCode();
        var credentialJson = Device.Create(await options.Content.ReadAsStringAsync(), Origin);
        (await Api.PostAsync("/api/auth/passkeys/register", new { credentialJson })).EnsureSuccessStatusCode();
    }

    public async Task<HttpResponseMessage> TryPasskeySignInAsync()
    {
        var options = await Api.PostAsync("/api/auth/passkeys/request-options", new { });
        options.EnsureSuccessStatusCode();
        var credentialJson = Device.Get(await options.Content.ReadAsStringAsync(), Origin, "localhost");
        return await Api.PostAsync("/api/auth/passkeys/sign-in", new { credentialJson });
    }

    public async Task SignInStronglyAsync() => (await TryPasskeySignInAsync()).EnsureSuccessStatusCode();

    /// <summary>Bestätigtes Konto, Passkey, anschließend damit angemeldet.</summary>
    public async Task SetUpAsync()
    {
        await AccountFixture.CreateConfirmedAsync(Api, Address);
        await SignInWithPasswordAsync();
        await AddPasskeyAsync();
        (await Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await SignInStronglyAsync();
    }

    public void Dispose()
    {
        Api.Dispose();
        Device.Dispose();
    }
}

public static class AdminFixture
{
    public const string InitialAddress = "spec-admin@example.test";

    private static readonly Lazy<Task<Actor>> Initial = new(CreateInitialAsync);
    private static readonly SemaphoreSlim Gate = new(1, 1); // Scenarios laufen parallel

    public static Task<Actor> InitialAsync() => Initial.Value;

    private static async Task<Actor> CreateInitialAsync()
    {
        var actor = new Actor(InitialAddress);
        await actor.SetUpAsync();
        actor.Id = await IdOfAsync(actor.Api, InitialAddress);
        return actor;
    }

    public static async Task<string> IdOfAsync(ApiClient admin, string address)
    {
        var response = await admin.PostAsync("/api/admin/users/search", new { search = address, page = 1 });
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        return page.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("email").GetString() == address).GetProperty("id").GetString()!;
    }

    /// <summary>Führt eine Aktion als erster Administrator mit frischer Anmeldung aus.</summary>
    public static async Task<T> AsInitialAsync<T>(Func<Actor, Task<T>> action)
    {
        var initial = await InitialAsync();
        await Gate.WaitAsync();
        try
        {
            await initial.SignInStronglyAsync();
            return await action(initial);
        }
        finally { Gate.Release(); }
    }

    public static async Task<Actor> NewAdministratorAsync()
    {
        var actor = new Actor();
        await actor.SetUpAsync();
        await AsInitialAsync(async initial =>
        {
            actor.Id = await IdOfAsync(initial.Api, actor.Address);
            (await initial.Api.PutAsync($"/api/admin/users/{actor.Id}/administrator", new { }))
                .EnsureSuccessStatusCode();
            return true;
        });
        return actor;
    }

    /// <summary>Protokolleinträge direkt aus der Datenbank; es gibt dafür bewusst keinen Endpoint.</summary>
    public static async Task<List<(string? ActorId, string Action)>> AuditAsync(string targetId)
    {
        var app = await AppUnderTest.GetAsync();
        await using var connection = new Npgsql.NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            """SELECT "ActorId", "Action" FROM "AdminAudit" WHERE "TargetId" = @target ORDER BY "Id" """, connection);
        command.Parameters.AddWithValue("target", targetId);
        await using var reader = await command.ExecuteReaderAsync();
        var entries = new List<(string?, string)>();
        while (await reader.ReadAsync())
            entries.Add((reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetString(1)));
        return entries;
    }
}
```
`AdminSteps.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class AdminSteps : IDisposable
{
    private const string Users = "/api/admin/users";

    private readonly List<Actor> _created = [];
    private readonly List<(Actor First, Actor Second)> _pairs = [];
    private readonly List<(HttpStatusCode First, HttpStatusCode Second)> _pairResults = [];
    private readonly List<(HttpStatusCode Status, string? Code)> _refusals = [];
    private Actor _admin = null!;
    private Actor _target = null!;
    private HttpResponseMessage? _response;
    private JsonElement _json;
    private string _marker = "";

    private Actor NewActor()
    {
        var actor = new Actor();
        _created.Add(actor);
        return actor;
    }

    private async Task<Actor> NewAdminAsync()
    {
        var actor = await AdminFixture.NewAdministratorAsync();
        _created.Add(actor);
        return actor;
    }

    private async Task AdminAndTargetAsync(bool confirmed = true)
    {
        _admin = await NewAdminAsync();
        _target = NewActor();
        if (confirmed) await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        else await AccountFixture.CreateUnconfirmedAsync(_target.Api, _target.Address);
        _target.Id = await AdminFixture.IdOfAsync(_admin.Api, _target.Address);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return body.Length == 0 ? null
            : JsonSerializer.Deserialize<JsonElement>(body).TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private Task<HttpResponseMessage> ActAsync(string action, string targetId, Actor? by = null) =>
        action == "grant" ? (by ?? _admin).Api.PutAsync($"{Users}/{targetId}/administrator", new { })
        : action == "revoke" ? (by ?? _admin).Api.DeleteAsync($"{Users}/{targetId}/administrator")
        : (by ?? _admin).Api.PostAsync($"{Users}/{targetId}/{action}", new { });

    private async Task SucceedsAsync(string action) =>
        await Assert.That((await ActAsync(action, _target.Id)).StatusCode).IsEqualTo(HttpStatusCode.NoContent);

    private async Task<JsonElement> DetailsAsync(string id) => await JsonAsync(await _admin.Api.GetAsync($"{Users}/{id}"));

    private static List<string?> RolesOf(JsonElement element) =>
        [.. element.GetProperty("roles").EnumerateArray().Select(r => r.GetString())];

    private static async Task EnableTwoFactorAsync(Actor actor)
    {
        var key = (await JsonAsync(await actor.Api.PostAsync("/api/auth/two-factor/setup", new { })))
            .GetProperty("sharedKey").GetString()!;
        (await actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.Code(key) })).EnsureSuccessStatusCode();
    }

    [Given("ein neu bestätigtes Konto ohne besondere Rechte")]
    public async Task GivenPlainAccount()
    {
        _target = NewActor();
        await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        await _target.SignInWithPasswordAsync();
    }

    [Then("besitzt es nur die Rolle {string}")]
    public async Task ThenOnlyRole(string role) =>
        await Assert.That(RolesOf(await JsonAsync(await _target.Api.GetAsync("/api/auth/me")))).IsEquivalentTo([role]);

    [Given("das als erster Administrator konfigurierte Konto wurde bestätigt")]
    public async Task GivenInitial() => _admin = await AdminFixture.InitialAsync();

    [Then("besitzt der erste Administrator die Rollen {string} und {string}")]
    public async Task ThenInitialRoles(string first, string second) =>
        await Assert.That(await AdminFixture.AsInitialAsync(async initial =>
            RolesOf(await JsonAsync(await initial.Api.GetAsync("/api/auth/me"))))).IsEquivalentTo([first, second]);

    [Then("die Vergabe durch die Anwendung ist protokolliert")]
    public async Task ThenBootstrapAudited() =>
        await Assert.That((await AdminFixture.AuditAsync(_admin.Id))
            .Contains((null, "GrantAdministrator"))).IsTrue();

    [Given("ein stark angemeldetes Konto ohne Admin-Rolle")]
    public async Task GivenStrongNonAdmin()
    {
        _admin = NewActor();
        await _admin.SetUpAsync();
    }

    [Given("ein nur mit Passwort angemeldeter Administrator")]
    public async Task GivenWeakAdmin()
    {
        _admin = await NewAdminAsync();
        (await _admin.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _admin.SignInWithPasswordAsync();
    }

    [When("es die Kontosuche aufruft")]
    [When("er die Kontosuche aufruft")]
    public async Task WhenSearchesAll() =>
        _response = await _admin.Api.PostAsync($"{Users}/search", new { search = "", page = 1 });

    [Then("wird der Zugriff ohne Daten verweigert")]
    public async Task ThenForbiddenEmpty()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await _response.Content.ReadAsStringAsync()).DoesNotContain("@");
    }

    [Then("wird er zur starken Anmeldung aufgefordert")]
    public async Task ThenNeedsStrong()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await CodeAsync(_response)).IsEqualTo("admin.strong_authentication_required");
    }

    [Given("zwei angemeldete Administratoren")]
    public async Task GivenTwoAdmins()
    {
        _admin = await NewAdminAsync();
        _target = await NewAdminAsync();
    }

    [When("der erste dem zweiten die Rolle entzieht")]
    public Task WhenRevokes() => SucceedsAsync("revoke");

    [Then("erhält der zweite sofort keinen Admin-Zugriff mehr")]
    public async Task ThenRevoked()
    {
        var response = await _target.Api.PostAsync($"{Users}/search", new { });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That((await _target.Api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Given("ein Administrator und {int} Konten mit gemeinsamem Namensteil")]
    public async Task GivenManyAccounts(int count)
    {
        _admin = await NewAdminAsync();
        _marker = $"liste{Guid.NewGuid():N}";
        using var visitor = new ApiClient();
        for (var i = 0; i < count; i++)
            await AccountFixture.CreateUnconfirmedAsync(visitor, $"{_marker}-{i:00}@example.test");
    }

    private async Task<JsonElement> SearchAsync(string search, int page) =>
        await JsonAsync(await _admin.Api.PostAsync($"{Users}/search", new { search, page }));

    [When("er nach diesem Namensteil sucht")]
    public async Task WhenSearches() => _json = await SearchAsync(_marker.ToUpperInvariant(), 1);

    [Then("sieht er {int} Konten auf der ersten und {int} Konto auf der zweiten Seite")]
    public async Task ThenPaged(int first, int second)
    {
        await Assert.That(_json.GetProperty("items").GetArrayLength()).IsEqualTo(first);
        await Assert.That(_json.GetProperty("total").GetInt32()).IsEqualTo(first + second);
        await Assert.That((await SearchAsync(_marker, 2)).GetProperty("items").GetArrayLength()).IsEqualTo(second);
    }

    [Then("Platzhalterzeichen in der Suche finden nichts zusätzlich")]
    public async Task ThenNoWildcards()
    {
        foreach (var search in new[] { $"%{_marker}", $"{_marker}_0", $@"{_marker}\" })
            await Assert.That((await SearchAsync(search, 1)).GetProperty("total").GetInt32()).IsEqualTo(0);
    }

    [Given("ein Administrator und ein Konto mit 2FA und Passkey")]
    public async Task GivenRichAccount()
    {
        _admin = await NewAdminAsync();
        _target = NewActor();
        await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        await _target.SignInWithPasswordAsync();
        await _target.AddPasskeyAsync();
        await EnableTwoFactorAsync(_target);
        _target.Id = await AdminFixture.IdOfAsync(_admin.Api, _target.Address);
    }

    [When("er das Konto öffnet")]
    public async Task WhenOpens() => _json = await DetailsAsync(_target.Id);

    [Then("sieht er Status und Rollen, aber keine Geheimnisse")]
    public async Task ThenNoSecrets()
    {
        // Positivliste: Jedes zusätzliche Feld muss bewusst hier aufgenommen werden.
        await Assert.That(_json.EnumerateObject().Select(p => p.Name).Order()).IsEquivalentTo(new[]
        {
            "id", "email", "displayName", "confirmed", "roles", "twoFactorEnabled", "passkeyCount",
            "blockedAt", "lockedOutUntil",
        }.Order());
        await Assert.That(_json.GetProperty("twoFactorEnabled").GetBoolean()).IsTrue();
        await Assert.That(_json.GetProperty("passkeyCount").GetInt32()).IsEqualTo(1);
        await Assert.That(RolesOf(_json)).IsEquivalentTo(["User"]);
    }

    [Given("ein Administrator und ein bestätigtes Zielkonto")]
    public Task GivenTarget() => AdminAndTargetAsync();

    [Given("ein Administrator und ein unbestätigtes Zielkonto")]
    public Task GivenUnconfirmedTarget() => AdminAndTargetAsync(confirmed: false);

    [Given("ein Administrator und ein angemeldetes Zielkonto mit Passkey")]
    public async Task GivenSignedInTarget()
    {
        await AdminAndTargetAsync();
        await _target.SignInWithPasswordAsync();
        await _target.AddPasskeyAsync();
    }

    [Given("ein Administrator und ein gesperrtes Zielkonto")]
    public async Task GivenBlockedTarget()
    {
        await AdminAndTargetAsync();
        await SucceedsAsync("block");
    }

    [Given("ein Administrator und ein gesperrtes Zielkonto mit automatischer Sperre")]
    public async Task GivenBlockedAndLockedTarget()
    {
        await AdminAndTargetAsync();
        for (var i = 0; i < 5; i++)
            await _target.Api.PostAsync("/api/auth/login", new { email = _target.Address, password = "falsches-passwort" });
        await SucceedsAsync("block");
        await Assert.That((await DetailsAsync(_target.Id)).GetProperty("lockedOutUntil").ValueKind)
            .IsEqualTo(JsonValueKind.String);
    }

    [Given("ein Administrator und ein angemeldetes Zielkonto mit 2FA")]
    public async Task GivenTargetWith2Fa()
    {
        await AdminAndTargetAsync();
        await _target.SignInWithPasswordAsync();
        await EnableTwoFactorAsync(_target);
    }

    [When("er dem Zielkonto die Administratorrolle gibt")]
    public Task WhenGrants() => SucceedsAsync("grant");

    [When("er das Zielkonto sperrt")]
    public Task WhenBlocks() => SucceedsAsync("block");

    [When("er das Zielkonto entsperrt")]
    public Task WhenUnblocks() => SucceedsAsync("unblock");

    [When("er die 2FA des Zielkontos zurücksetzt")]
    public Task WhenResets2Fa() => SucceedsAsync("reset-two-factor");

    [When("er die Bestätigung erneut senden lässt")]
    public Task WhenResends() => SucceedsAsync("resend-confirmation");

    [Then("besitzt das Zielkonto die Rolle {string}")]
    public async Task ThenTargetRole(string role) =>
        await Assert.That(RolesOf(await DetailsAsync(_target.Id)).Contains(role)).IsTrue();

    [Then("die Aktion {string} ist mit Akteur und Ziel protokolliert")]
    public async Task ThenAudited(string action) =>
        await Assert.That(await AdminFixture.AuditAsync(_target.Id)).IsEquivalentTo([((string?)_admin.Id, action)]);

    [Then("das Zielkonto erhält die Nachricht {string}")]
    public Task ThenTargetMail(string subject) => Mailbox.WaitForAsync(_target.Address, subject);

    // Im Testlauf prüft die API Sitzungen alle 2 s; die Vorgabe von 1 min deckt ein Konfigurationstest ab.
    [Then("endet die Sitzung des Zielkontos")]
    public async Task ThenTargetSessionEnds()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        await Assert.That((await _target.Api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("weder Passwort noch Passkey ermöglichen dem Zielkonto eine Anmeldung")]
    public async Task ThenNoSignIn()
    {
        var password = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = AccountFixture.Password });
        await Assert.That(password.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await CodeAsync(password)).IsEqualTo("credentials.invalid");
        await Assert.That((await _target.TryPasskeySignInAsync()).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [When("das Passwort des Zielkontos zurückgesetzt wird")]
    public async Task WhenTargetRecovers()
    {
        (await _target.Api.PostAsync("/api/auth/forgot-password", new { email = _target.Address }))
            .EnsureSuccessStatusCode();
        var (accountId, token) = await AccountFixture.LinkAsync(_target.Address, "Passwort zurücksetzen", "reset-password");
        (await _target.Api.PostAsync("/api/auth/reset-password",
            new { accountId, token, password = "ein-neues-langes-passwort" })).EnsureSuccessStatusCode();
    }

    [Then("bleibt das Zielkonto gesperrt")]
    public async Task ThenStillBlocked()
    {
        var response = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = "ein-neues-langes-passwort" });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await DetailsAsync(_target.Id)).GetProperty("blockedAt").ValueKind)
            .IsEqualTo(JsonValueKind.String);
    }

    [Then("kann sich das Zielkonto wieder mit Passwort anmelden")]
    public async Task ThenTargetSignsIn()
    {
        var response = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = AccountFixture.Password });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("sind 2FA und Wiederherstellungscodes des Zielkontos entfernt")]
    public async Task ThenNo2Fa()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        using var fresh = new ApiClient();
        (await fresh.PostAsync("/api/auth/login", new { email = _target.Address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        var status = await JsonAsync(await fresh.GetAsync("/api/auth/two-factor"));
        await Assert.That(status.GetProperty("enabled").GetBoolean()).IsFalse();
        await Assert.That(status.GetProperty("recoveryCodesLeft").GetInt32()).IsEqualTo(0);
    }

    [Given("ein angemeldeter Administrator mit 2FA")]
    public async Task GivenAdminWith2Fa()
    {
        _admin = await NewAdminAsync();
        await EnableTwoFactorAsync(_admin);
    }

    [When("er sich selbst sperren, die Rolle entziehen und die 2FA zurücksetzen will")]
    public async Task WhenActsOnSelf()
    {
        foreach (var action in new[] { "block", "revoke", "reset-two-factor" })
        {
            var response = await ActAsync(action, _admin.Id);
            _refusals.Add((response.StatusCode, await CodeAsync(response)));
        }
    }

    [Then("wird jede dieser Aktionen abgelehnt")]
    public async Task ThenAllRefused()
    {
        await Assert.That(_refusals.All(r => r == (HttpStatusCode.Conflict, "admin.self"))).IsTrue();
        await Assert.That(_refusals.Count).IsEqualTo(3);
        var details = await DetailsAsync(_admin.Id);
        await Assert.That(RolesOf(details).Contains("Administrator")).IsTrue();
        await Assert.That(details.GetProperty("twoFactorEnabled").GetBoolean()).IsTrue();
    }

    [Given("{int} Paare angemeldeter Administratoren")]
    public async Task GivenPairs(int count)
    {
        for (var i = 0; i < count; i++) _pairs.Add((await NewAdminAsync(), await NewAdminAsync()));
    }

    [When("sich in jedem Paar beide gleichzeitig die Rolle entziehen")]
    public async Task WhenRevokeEachOther()
    {
        foreach (var (first, second) in _pairs)
        {
            var responses = await Task.WhenAll(
                ActAsync("revoke", second.Id, by: first), ActAsync("revoke", first.Id, by: second));
            _pairResults.Add((responses[0].StatusCode, responses[1].StatusCode));
        }
    }

    [Then("bleibt in jedem Paar genau ein Administrator")]
    public async Task ThenOneRemains()
    {
        for (var i = 0; i < _pairs.Count; i++)
        {
            var (a, b) = _pairResults[i];
            await Assert.That(new[] { a, b }.Order()).IsEquivalentTo(
                new[] { HttpStatusCode.NoContent, HttpStatusCode.Forbidden }.Order());
            var (first, second) = _pairs[i];
            var remaining = await AdminFixture.AsInitialAsync(async initial =>
            {
                var count = 0;
                foreach (var actor in new[] { first, second })
                    if (RolesOf(await JsonAsync(await initial.Api.GetAsync($"{Users}/{actor.Id}"))).Contains("Administrator"))
                        count++;
                return count;
            });
            await Assert.That(remaining).IsEqualTo(1);
        }
    }

    [Then("erhält das Zielkonto eine zweite Bestätigungsnachricht")]
    public Task ThenSecondConfirmation() =>
        Mailbox.WaitForAsync(_target.Address, AccountFixture.ConfirmationSubject, count: 2);

    public void Dispose() => _created.ForEach(a => a.Dispose());
}
```
`Mailbox.ForAsync` liest nur die jüngsten 500 Nachrichten. Reicht das im Gesamtlauf nicht, in `Mailbox.ForAsync` auf die Suche von Mailpit umstellen: `/api/v1/search?query={Uri.EscapeDataString($"to:\"{address}\"")}&limit=500`.

Dieses Scenario **„Konfiguration nach der Ersteinrichtung“** deckt `AdministrationTests.WithExistingAdministrator_ConfigurationHasNoEffect` ab: Im gemeinsamen Testlauf lässt sich die konfigurierte Adresse nur einmal bestätigen.
- [x] **Step 5:** `dotnet test --solution App.slnx` → alle grün (zweimal ausführen).
- [x] **Step 6:** `git add src Tests && git commit -m "feat(admin): add administration api and initial administrator"`

---

### Task 5: Web – Navigation, Rollen, Kontoliste

**Files:**
- Create: `src/web/src/app/features/admin/{admin.service.ts,admin-errors.ts,admin-notices.component.ts,user-list.page.ts,user-list.page.html}`, `Tests/web/admin-user-list.spec.ts`
- Modify: `src/web/src/app/core/{session.service.ts,auth-api.ts}`, `app.html`, `app.routes.ts`, `features/profile/{profile.page.ts,reauthentication-notice.component.ts}`, `public/i18n/{de,en}.json`, `Tests/web/{app.spec.ts,profile.page.spec.ts}`

**Interfaces:**
- Produces: `AdminService.search(search, page) → Observable<AccountPage>`, `.details(id)`, `.act(id, action: AdminActionName)`; `adminFailure(error) → AdminFailure`; `<app-admin-notices [failure]="…" returnUrl="…">`.

- [x] **Step 1: Failing Tests** – in `app.spec.ts` ergänzen:
```ts
  it('zeigt den Admin-Menüpunkt nur Administratoren', async () => {
    const { after } = await renderWith(200, { email: 'a@example.test', roles: ['User', 'Administrator'] });
    expect(after).toEqual(['App', 'Profil', 'Administration', 'Abmelden']);
  });
```
(Der bestehende Test „zeigt angemeldet Profil und Abmelden“ deckt den Fall ohne Rolle ab.)

In `profile.page.spec.ts` im Aufbau, der die Sitzung lädt, `roles: ['User', 'Administrator']` mitgeben und prüfen:
```ts
    expect(element.querySelector('[data-test="roles"]')?.textContent).toContain('Benutzer, Administrator');
```
`admin-user-list.spec.ts`
```ts
import { ComponentFixture } from '@angular/core/testing';
import { UserListPage } from '../../src/web/src/app/features/admin/user-list.page';
import { expectPost, render, setup, submit, type } from './testing';

const account = {
  id: 'id-1', email: 'max@example.test', displayName: 'Max', confirmed: true,
  roles: ['User', 'Administrator'], twoFactorEnabled: true, blocked: false,
};
const page = (items: unknown[], total = items.length, number = 1) => ({ items, page: number, pageSize: 20, total });

describe('Kontoliste', () => {
  beforeEach(() => setup());
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function open(body: unknown = page([account], 21)) {
    const rendered = await render(UserListPage);
    expectPost(rendered.http, '/api/admin/users/search').flush(body as object);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, selector: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(selector)!.click();
    await fixture.whenStable();
  };

  it('zeigt Konten als beschriftete Tabelle mit Rollen und Status und meldet die Anzahl', async () => {
    const { element } = await open();

    expect(element.querySelector('table caption')).not.toBeNull();
    expect(element.querySelectorAll('th[scope="col"]').length).toBe(4);
    expect(element.querySelector('tbody a')?.getAttribute('href')).toBe('/admin/users/id-1');
    expect(element.querySelector('tbody')?.textContent).toContain('Administrator');
    expect(element.querySelector('[role="status"]')?.textContent).toContain('21');
  });

  it('sucht per POST, sodass der Suchbegriff nicht in der URL steht', async () => {
    const { fixture, http } = await open();

    await type(fixture, '#search', 'max@');
    await submit(fixture);

    const request = expectPost(http, '/api/admin/users/search');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ search: 'max@', page: 1 });
    request.flush(page([]));
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Keine Konten gefunden');
  });

  it('blättert und sperrt die Schaltflächen an den Rändern', async () => {
    const { fixture, element, http } = await open();
    expect(element.querySelector<HTMLButtonElement>('[data-test="previous"]')!.disabled).toBe(true);

    await click(fixture, '[data-test="next"]');
    const request = expectPost(http, '/api/admin/users/search');
    expect(request.request.body).toEqual({ search: '', page: 2 });
    request.flush(page([account], 21, 2));
    await fixture.whenStable();

    expect(element.querySelector<HTMLButtonElement>('[data-test="next"]')!.disabled).toBe(true);
  });

  it.each([
    [{ code: 'admin.strong_authentication_required' }, 'Richte 2FA oder einen Passkey ein'],
    [null, 'keinen Zugriff'],
  ])('erklärt eine Ablehnung ohne Daten anzuzeigen', async (body, message) => {
    const rendered = await render(UserListPage);
    expectPost(rendered.http, '/api/admin/users/search').flush(body, { status: 403, statusText: 'Forbidden' });
    await rendered.fixture.whenStable();

    expect(rendered.element.querySelector('[role="alert"]')?.textContent).toContain(message);
    expect(rendered.element.querySelector('table')).toBeNull();
  });
});
```
- [x] **Step 2:** `npm run test:web` → FAIL.
- [x] **Step 3: Implementierung**

`session.service.ts`: `import { Injectable, computed, inject, signal } …`; in `Session` ergänzen `roles?: string[];`; in der Klasse:
```ts
  /** Nur für die Anzeige; geschützt wird auf dem Server. */
  readonly isAdministrator = computed(() => this._session()?.roles?.includes('Administrator') ?? false);
```
`app.html`, nach dem Profil-Link:
```html
          @if (sessions.isAdministrator()) {
            <a class="nav-link" routerLink="/admin/users">{{ t('shell.admin') }}</a>
          }
```
`profile.page.ts`, nach „Angemeldet als“:
```html
        <p data-test="roles">
          {{ t('profile.roles') }}
          @for (role of session.roles ?? []; track role) {
            <span>{{ t('roles.' + role) }}{{ $last ? '' : ', ' }}</span>
          }
        </p>
```
`reauthentication-notice.component.ts`: `input` importieren, `readonly returnUrl = input('/profile');` ergänzen und `queryParams: { returnUrl: this.returnUrl() }` verwenden.

`app.routes.ts`:
```ts
  {
    path: 'admin/users',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-list.page').then((m) => m.UserListPage),
  },
```
`admin.service.ts`
```ts
import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AuthApi } from '../../core/auth-api';

export interface AccountSummary {
  id: string;
  email: string;
  displayName: string | null;
  confirmed: boolean;
  roles: string[];
  twoFactorEnabled: boolean;
  blocked: boolean;
}

export interface AccountDetails extends Omit<AccountSummary, 'blocked'> {
  passkeyCount: number;
  blockedAt: string | null;
  lockedOutUntil: string | null;
}

export interface AccountPage {
  items: AccountSummary[];
  page: number;
  pageSize: number;
  total: number;
}

export type AdminActionName = 'grant' | 'revoke' | 'block' | 'unblock' | 'resetTwoFactor' | 'resend';

const paths: Record<Exclude<AdminActionName, 'grant' | 'revoke'>, string> = {
  block: 'block', unblock: 'unblock', resetTwoFactor: 'reset-two-factor', resend: 'resend-confirmation',
};

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(AuthApi);
  private readonly base = '/api/admin/users';

  /** POST, damit Suchbegriffe nicht in URLs und Logs landen. */
  search(search: string, page: number): Observable<AccountPage> {
    return this.api.post<AccountPage>(`${this.base}/search`, { search, page });
  }

  details(id: string): Observable<AccountDetails> {
    return this.http.get<AccountDetails>(this.url(id));
  }

  act(id: string, action: AdminActionName): Observable<void> {
    if (action === 'grant') return this.api.put(`${this.url(id)}/administrator`, {});
    if (action === 'revoke') return this.api.delete(`${this.url(id)}/administrator`);
    return this.api.post(`${this.url(id)}/${paths[action]}`, {});
  }

  private url(id: string): string {
    return `${this.base}/${encodeURIComponent(id)}`;
  }
}
```
`admin-errors.ts`
```ts
import { HttpErrorResponse } from '@angular/common/http';
import { errorKeys } from '../../core/error-keys';
import { needsReauthentication } from '../profile/reauthentication-notice.component';

export type AdminFailure =
  | { kind: 'reauthentication' }
  | { kind: 'messages'; keys: string[] };

const conflicts: Record<string, string> = {
  'admin.self': 'admin.errors.self',
  'admin.unconfirmed': 'admin.errors.unconfirmed',
  'admin.not_applicable': 'admin.errors.notApplicable',
};

export function adminFailure(error: HttpErrorResponse): AdminFailure {
  if (needsReauthentication(error)) return { kind: 'reauthentication' };
  const messages = (...keys: string[]): AdminFailure => ({ kind: 'messages', keys });
  if (error.status === 403) {
    return messages(error.error?.code === 'admin.strong_authentication_required'
      ? 'admin.errors.strongRequired' : 'admin.errors.forbidden');
  }
  if (error.status === 404) return messages('admin.errors.notFound');
  if (error.status === 409) return messages(conflicts[error.error?.code] ?? 'errors.unexpected');
  return messages(...errorKeys(error));
}
```
`admin-notices.component.ts`
```ts
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ReauthenticationNotice } from '../profile/reauthentication-notice.component';
import { AdminFailure } from './admin-errors';

@Component({
  selector: 'app-admin-notices',
  imports: [TranslocoDirective, ReauthenticationNotice, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-container *transloco="let t">
      @if (failure(); as current) {
        @if (current.kind === 'reauthentication') {
          <app-reauthentication-notice [returnUrl]="returnUrl()" />
        } @else {
          <div class="alert theme-danger" role="alert">
            @for (key of current.keys; track key) {
              <p class="mb-0">{{ t(key) }}</p>
              @if (key === 'admin.errors.strongRequired') {
                <a routerLink="/profile">{{ t('shell.profile') }}</a>
              }
            }
          </div>
        }
      }
    </ng-container>
  `,
})
export class AdminNotices {
  readonly failure = input<AdminFailure | null>(null);
  readonly returnUrl = input('/admin/users');
}
```
`user-list.page.ts`
```ts
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { AdminFailure, adminFailure } from './admin-errors';
import { AdminNotices } from './admin-notices.component';
import { AccountPage, AdminService } from './admin.service';

@Component({
  selector: 'app-user-list-page',
  imports: [ReactiveFormsModule, RouterLink, TranslocoDirective, AdminNotices],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-list.page.html',
})
export class UserListPage {
  private readonly admin = inject(AdminService);

  protected readonly form = inject(NonNullableFormBuilder).group({ search: [''] });
  protected readonly result = signal<AccountPage | null>(null);
  protected readonly failure = signal<AdminFailure | null>(null);
  protected readonly busy = signal(false);
  protected readonly pages = computed(() => {
    const current = this.result();
    return current ? Math.max(1, Math.ceil(current.total / current.pageSize)) : 1;
  });
  /** Die zuletzt abgeschickte Suche; Tippen ohne Absenden ändert das Blättern nicht. */
  private search = '';

  constructor() {
    this.load(1);
  }

  protected submit(): void {
    this.search = this.form.getRawValue().search.trim();
    this.load(1);
  }

  protected load(page: number): void {
    this.busy.set(true);
    this.failure.set(null);
    this.admin.search(this.search, page).subscribe({
      next: (result) => {
        this.busy.set(false);
        this.result.set(result);
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.result.set(null);
        this.failure.set(adminFailure(error));
      },
    });
  }
}
```
`user-list.page.html`
```html
<ng-container *transloco="let t">
  <h1>{{ t('admin.title') }}</h1>

  <form class="d-flex flex-wrap gap-2 align-items-end mb-3" [formGroup]="form" (ngSubmit)="submit()" role="search"
    novalidate>
    <div>
      <label class="form-label" for="search">{{ t('admin.search') }}</label>
      <input id="search" type="search" class="form-control" formControlName="search" maxlength="254" />
    </div>
    <button type="submit" class="btn-solid theme-primary" [disabled]="busy()">{{ t('admin.searchSubmit') }}</button>
  </form>

  <app-admin-notices [failure]="failure()" />

  <p role="status">
    @if (result(); as current) {
      {{ current.total ? t('admin.found', { total: current.total }) : t('admin.none') }}
    }
  </p>

  @if (result(); as current) {
    @if (current.items.length) {
      <div class="table-responsive">
        <table class="table">
          <caption class="visually-hidden">{{ t('admin.caption') }}</caption>
          <thead>
            <tr>
              <th scope="col">{{ t('admin.email') }}</th>
              <th scope="col">{{ t('admin.displayName') }}</th>
              <th scope="col">{{ t('admin.roles') }}</th>
              <th scope="col">{{ t('admin.state') }}</th>
            </tr>
          </thead>
          <tbody>
            @for (account of current.items; track account.id) {
              <tr>
                <th scope="row"><a [routerLink]="['/admin/users', account.id]">{{ account.email }}</a></th>
                <td>{{ account.displayName }}</td>
                <td>
                  @for (role of account.roles; track role) {
                    <span>{{ t('roles.' + role) }}{{ $last ? '' : ', ' }}</span>
                  }
                </td>
                <td>
                  {{ account.blocked ? t('admin.blocked') : account.confirmed ? t('admin.active') : t('admin.unconfirmed') }}
                  @if (account.twoFactorEnabled) {
                    · {{ t('admin.twoFactor') }}
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    }
    <nav class="d-flex gap-2 align-items-center" [attr.aria-label]="t('admin.pagination')">
      <button type="button" class="btn-outline theme-primary" data-test="previous"
        [disabled]="busy() || current.page <= 1" (click)="load(current.page - 1)">{{ t('admin.previous') }}</button>
      <span>{{ t('admin.pageOf', { page: current.page, pages: pages() }) }}</span>
      <button type="button" class="btn-outline theme-primary" data-test="next"
        [disabled]="busy() || current.page >= pages()" (click)="load(current.page + 1)">{{ t('admin.next') }}</button>
    </nav>
  }
</ng-container>
```
i18n `de.json`: `shell.admin: "Administration"`, `profile.roles: "Rollen:"`, neu:
```json
  "roles": { "User": "Benutzer", "Administrator": "Administrator" },
  "admin": {
    "title": "Benutzerverwaltung",
    "search": "Suche nach E-Mail oder Anzeigename",
    "searchSubmit": "Suchen",
    "found": "Gefundene Konten: {{total}}",
    "none": "Keine Konten gefunden.",
    "caption": "Konten",
    "email": "E-Mail-Adresse",
    "displayName": "Anzeigename",
    "roles": "Rollen",
    "state": "Status",
    "active": "Aktiv",
    "unconfirmed": "Unbestätigt",
    "blocked": "Gesperrt",
    "twoFactor": "2FA",
    "pagination": "Seiten",
    "previous": "Zurück",
    "next": "Weiter",
    "pageOf": "Seite {{page}} von {{pages}}",
    "errors": {
      "strongRequired": "Für die Administration brauchst du eine starke Anmeldung. Richte 2FA oder einen Passkey ein und melde dich damit neu an.",
      "forbidden": "Du hast keinen Zugriff auf diese Funktion.",
      "notFound": "Dieses Konto gibt es nicht.",
      "self": "Diese Aktion kannst du nicht auf dein eigenes Konto anwenden.",
      "unconfirmed": "Das Konto ist noch nicht bestätigt.",
      "notApplicable": "Diese Aktion passt nicht zum aktuellen Zustand des Kontos."
    }
  }
```
`en.json` entsprechend: `shell.admin: "Administration"`, `profile.roles: "Roles:"`,
```json
  "roles": { "User": "User", "Administrator": "Administrator" },
  "admin": {
    "title": "User administration",
    "search": "Search by email or display name",
    "searchSubmit": "Search",
    "found": "Accounts found: {{total}}",
    "none": "No accounts found.",
    "caption": "Accounts",
    "email": "Email address",
    "displayName": "Display name",
    "roles": "Roles",
    "state": "State",
    "active": "Active",
    "unconfirmed": "Unconfirmed",
    "blocked": "Blocked",
    "twoFactor": "2FA",
    "pagination": "Pages",
    "previous": "Previous",
    "next": "Next",
    "pageOf": "Page {{page}} of {{pages}}",
    "errors": {
      "strongRequired": "The administration requires a strong sign-in. Set up 2FA or a passkey and sign in with it again.",
      "forbidden": "You do not have access to this function.",
      "notFound": "This account does not exist.",
      "self": "You cannot apply this action to your own account.",
      "unconfirmed": "The account is not confirmed yet.",
      "notApplicable": "This action does not match the current state of the account."
    }
  }
```
- [x] **Step 4:** `npm run test:web && npm run build:web` → grün.
- [x] **Step 5:** `git add src/web Tests/web && git commit -m "feat(web): add admin menu, roles and account list"`

---

### Task 6: Web – Kontodetail und Aktionen

**Files:**
- Create: `src/web/src/app/features/admin/{user-detail.page.ts,user-detail.page.html}`, `Tests/web/admin-user-detail.spec.ts`
- Modify: `app.routes.ts`, `public/i18n/{de,en}.json`

- [x] **Step 1: Failing Test** – `admin-user-detail.spec.ts`
```ts
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { SessionService } from '../../src/web/src/app/core/session.service';
import { UserDetailPage } from '../../src/web/src/app/features/admin/user-detail.page';
import { expectPost, render, setup } from './testing';

const details = {
  id: 'id-1', email: 'max@example.test', displayName: 'Max', confirmed: true, roles: ['User'],
  twoFactorEnabled: true, passkeyCount: 2, blockedAt: null, lockedOutUntil: null,
};

describe('Kontodetail', () => {
  beforeEach(() => {
    setup();
    TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { paramMap: convertToParamMap({ id: 'id-1' }) } } });
    HTMLDialogElement.prototype.showModal ??= function (this: HTMLDialogElement) { this.open = true; };
    HTMLDialogElement.prototype.close ??= function (this: HTMLDialogElement) { this.open = false; };
  });
  afterEach(() => {
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  async function open(body: object = details, ownEmail = 'admin@example.test') {
    const rendered = await render(UserDetailPage);
    TestBed.inject(SessionService).load().subscribe();
    rendered.http.expectOne('/api/auth/me').flush({ email: ownEmail, language: 'de', theme: 'system' });
    rendered.http.expectOne('/api/admin/users/id-1').flush(body);
    await rendered.fixture.whenStable();
    return rendered;
  }

  const click = async (fixture: ComponentFixture<unknown>, name: string) => {
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(`[data-test="${name}"]`)!.click();
    await fixture.whenStable();
  };
  const actions = (element: HTMLElement) =>
    [...element.querySelectorAll('[data-test="actions"] button')].map((b) => b.getAttribute('data-test'));

  it('zeigt Status, Rollen und die Anzahl der Passkeys', async () => {
    const { element } = await open();

    const text = element.querySelector('dl')!.textContent!;
    expect(text).toContain('Benutzer');
    expect(text).toContain('2');
    expect(actions(element)).toEqual(['grant', 'block', 'resetTwoFactor']);
  });

  it.each([
    [{ ...details, confirmed: false, twoFactorEnabled: false }, ['block', 'resend']],
    [{ ...details, blockedAt: '2026-11-25T10:00:00+00:00', roles: ['User', 'Administrator'] },
      ['revoke', 'unblock', 'resetTwoFactor']],
    [{ ...details, lockedOutUntil: '2026-11-25T10:15:00+00:00' }, ['grant', 'block', 'unblock', 'resetTwoFactor']],
  ])('bietet passende Aktionen an', async (body, expected) => {
    const { element } = await open(body);

    expect(actions(element)).toEqual(expected);
  });

  it('bietet beim eigenen Konto nichts an, was sich gegen einen selbst richtet', async () => {
    const { element } = await open({ ...details, roles: ['User', 'Administrator'] }, 'max@example.test');

    expect(actions(element)).toEqual([]);
  });

  it('sperrt erst nach Bestätigung und lädt danach neu', async () => {
    const { fixture, element, http } = await open();

    await click(fixture, 'block');
    http.expectNone('/api/auth/antiforgery');
    const dialog = element.querySelector('dialog')!;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('max@example.test');

    await click(fixture, 'confirm');
    const request = expectPost(http, '/api/admin/users/id-1/block');
    expect(request.request.method).toBe('POST');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    http.expectOne('/api/admin/users/id-1').flush({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });
    await fixture.whenStable();

    expect(element.querySelector('[role="status"]')?.textContent).toContain('ausgeführt');
    expect(actions(element)).toContain('unblock');
  });

  it('entsperrt ohne Dialog', async () => {
    const { fixture, http } = await open({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });

    await click(fixture, 'unblock');

    expectPost(http, '/api/admin/users/id-1/unblock').flush(null, { status: 204, statusText: 'No Content' });
  });

  it.each([
    [{ code: 'auth.reauthentication_required' }, 403, 'app-reauthentication-notice'],
    [{ code: 'admin.self' }, 409, '[role="alert"]'],
  ])('erklärt eine abgelehnte Aktion', async (body, status, selector) => {
    const { fixture, element, http } = await open({ ...details, blockedAt: '2026-11-25T10:00:00+00:00' });

    await click(fixture, 'unblock');
    expectPost(http, '/api/admin/users/id-1/unblock').flush(body, { status, statusText: 'x' });
    await fixture.whenStable();

    expect(element.querySelector(selector)).not.toBeNull();
  });
});
```
- [x] **Step 2:** `npm run test:web` → FAIL.
- [x] **Step 3: Implementierung** – Route nach `admin/users`:
```ts
  {
    path: 'admin/users/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./features/admin/user-detail.page').then((m) => m.UserDetailPage),
  },
```
`user-detail.page.ts`
```ts
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { PreferencesService } from '../../core/preferences.service';
import { SessionService } from '../../core/session.service';
import { AdminFailure, adminFailure } from './admin-errors';
import { AdminNotices } from './admin-notices.component';
import { AccountDetails, AdminActionName, AdminService } from './admin.service';

const needsConfirmation: readonly AdminActionName[] = ['grant', 'revoke', 'block', 'resetTwoFactor'];

@Component({
  selector: 'app-user-detail-page',
  imports: [RouterLink, TranslocoDirective, AdminNotices],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-detail.page.html',
})
export class UserDetailPage {
  private readonly admin = inject(AdminService);
  private readonly sessions = inject(SessionService);
  private readonly preferences = inject(PreferencesService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id') ?? '';
  protected readonly returnUrl = `/admin/users/${encodeURIComponent(this.id)}`;

  protected readonly account = signal<AccountDetails | null>(null);
  protected readonly pending = signal<AdminActionName | null>(null);
  protected readonly failure = signal<AdminFailure | null>(null);
  protected readonly done = signal(false);
  protected readonly busy = signal(false);

  /** Rein für die Bedienung; die Regeln prüft der Server. */
  protected readonly actions = computed<AdminActionName[]>(() => {
    const account = this.account();
    if (!account) return [];
    const self = account.email === this.sessions.session()?.email;
    const isAdministrator = account.roles.includes('Administrator');
    const offered: [AdminActionName, boolean][] = [
      ['grant', !isAdministrator && account.confirmed],
      ['revoke', isAdministrator && !self],
      ['block', !account.blockedAt && !self],
      ['unblock', !!account.blockedAt || !!account.lockedOutUntil],
      ['resetTwoFactor', account.twoFactorEnabled && !self],
      ['resend', !account.confirmed],
    ];
    return offered.filter(([, applies]) => applies).map(([name]) => name);
  });

  private readonly dateFormat = computed(() =>
    new Intl.DateTimeFormat(this.preferences.language() === 'de' ? 'de-DE' : 'en-US', {
      dateStyle: 'medium', timeStyle: 'short',
    }));

  constructor() {
    this.load();
  }

  protected date(value: string): string {
    return this.dateFormat().format(new Date(value));
  }

  protected choose(action: AdminActionName): void {
    if (!needsConfirmation.includes(action)) {
      this.run(action);
      return;
    }
    this.pending.set(action);
    this.dialog()?.nativeElement.showModal();
  }

  protected closeDialog(): void {
    this.dialog()?.nativeElement.close();
  }

  protected confirm(): void {
    const action = this.pending();
    this.closeDialog();
    if (action) this.run(action);
  }

  private run(action: AdminActionName): void {
    this.busy.set(true);
    this.done.set(false);
    this.failure.set(null);
    this.admin.act(this.id, action).subscribe({
      // 204 liefert je nach Umgebung keinen next-Wert; complete genügt.
      complete: () => {
        this.busy.set(false);
        this.done.set(true);
        this.load();
      },
      error: (error: HttpErrorResponse) => {
        this.busy.set(false);
        this.failure.set(adminFailure(error));
      },
    });
  }

  private load(): void {
    this.admin.details(this.id).subscribe({
      next: (account) => this.account.set(account),
      error: (error: HttpErrorResponse) => {
        this.account.set(null);
        this.failure.set(adminFailure(error));
      },
    });
  }
}
```
`user-detail.page.html`
```html
<ng-container *transloco="let t">
  <p><a routerLink="/admin/users">{{ t('admin.backToList') }}</a></p>
  <h1>{{ t('admin.detailTitle') }}</h1>

  <app-admin-notices [failure]="failure()" [returnUrl]="returnUrl" />
  <p role="status">{{ done() ? t('admin.done') : '' }}</p>

  @if (account(); as current) {
    <dl>
      <dt>{{ t('admin.email') }}</dt>
      <dd>{{ current.email }}</dd>
      <dt>{{ t('admin.displayName') }}</dt>
      <dd>{{ current.displayName || '–' }}</dd>
      <dt>{{ t('admin.roles') }}</dt>
      <dd>
        @for (role of current.roles; track role) {
          <span>{{ t('roles.' + role) }}{{ $last ? '' : ', ' }}</span>
        }
      </dd>
      <dt>{{ t('admin.confirmation') }}</dt>
      <dd>{{ current.confirmed ? t('admin.yes') : t('admin.no') }}</dd>
      <dt>{{ t('admin.twoFactor') }}</dt>
      <dd>{{ current.twoFactorEnabled ? t('admin.yes') : t('admin.no') }}</dd>
      <dt>{{ t('admin.passkeys') }}</dt>
      <dd>{{ current.passkeyCount }}</dd>
      <dt>{{ t('admin.block') }}</dt>
      <dd>{{ current.blockedAt ? t('admin.since', { date: date(current.blockedAt) }) : t('admin.no') }}</dd>
      <dt>{{ t('admin.lockout') }}</dt>
      <dd>{{ current.lockedOutUntil ? t('admin.until', { date: date(current.lockedOutUntil) }) : t('admin.no') }}</dd>
    </dl>

    <h2>{{ t('admin.actionsTitle') }}</h2>
    <div class="d-flex flex-wrap gap-2" data-test="actions">
      @for (action of actions(); track action) {
        <button type="button" class="btn-outline theme-primary" [attr.data-test]="action" [disabled]="busy()"
          (click)="choose(action)">{{ t('admin.actions.' + action) }}</button>
      }
    </div>
  }

  <dialog #dialog class="dialog" aria-labelledby="admin-confirm-title">
    @if (pending(); as action) {
      <div class="dialog-header">
        <h2 class="dialog-title" id="admin-confirm-title">{{ t('admin.actions.' + action) }}</h2>
      </div>
      <div class="dialog-body">
        <p><strong>{{ account()?.email }}</strong></p>
        <p class="mb-0">{{ t('admin.warnings.' + action) }}</p>
      </div>
      <div class="dialog-footer">
        <button type="button" class="btn-solid theme-secondary" (click)="closeDialog()">{{ t('twoFactor.cancel') }}</button>
        <button type="button" class="btn-solid theme-danger" data-test="confirm" (click)="confirm()">
          {{ t('admin.actions.' + action) }}
        </button>
      </div>
    }
  </dialog>
</ng-container>
```
Der Dialog wird per `showModal()` geöffnet, bevor Angular seinen Inhalt gerendert hat. Der Test prüft, dass Titel und Adresse danach vorhanden sind; liegt der Fokus im Browser nicht im Dialog, `showModal()` per `afterNextRender` aufrufen.

i18n unter `admin` ergänzen, `de.json`:
```json
    "detailTitle": "Konto",
    "backToList": "Zurück zur Liste",
    "confirmation": "E-Mail bestätigt",
    "passkeys": "Passkeys",
    "block": "Administrative Sperre",
    "lockout": "Automatische Sperre",
    "yes": "Ja",
    "no": "Nein",
    "since": "seit {{date}}",
    "until": "bis {{date}}",
    "done": "Die Aktion wurde ausgeführt.",
    "actionsTitle": "Aktionen",
    "actions": {
      "grant": "Zum Administrator machen",
      "revoke": "Administratorrolle entziehen",
      "block": "Konto sperren",
      "unblock": "Konto entsperren",
      "resetTwoFactor": "2FA zurücksetzen",
      "resend": "Bestätigung erneut senden"
    },
    "warnings": {
      "grant": "Das Konto darf danach alle Konten verwalten.",
      "revoke": "Das Konto verliert sofort den Zugriff auf die Administration.",
      "block": "Die Anmeldung mit Passwort und Passkey wird gesperrt, laufende Sitzungen enden.",
      "resetTwoFactor": "2FA und Wiederherstellungscodes werden entfernt, laufende Sitzungen enden. Prüfe vorher die Identität der Person."
    }
```
`en.json`:
```json
    "detailTitle": "Account",
    "backToList": "Back to the list",
    "confirmation": "Email confirmed",
    "passkeys": "Passkeys",
    "block": "Administrative block",
    "lockout": "Automatic lockout",
    "yes": "Yes",
    "no": "No",
    "since": "since {{date}}",
    "until": "until {{date}}",
    "done": "The action was carried out.",
    "actionsTitle": "Actions",
    "actions": {
      "grant": "Make administrator",
      "revoke": "Remove administrator role",
      "block": "Block account",
      "unblock": "Unblock account",
      "resetTwoFactor": "Reset 2FA",
      "resend": "Resend confirmation"
    },
    "warnings": {
      "grant": "The account will be able to manage all accounts.",
      "revoke": "The account loses access to the administration immediately.",
      "block": "Sign-in with password and passkey is blocked, active sessions end.",
      "resetTwoFactor": "2FA and recovery codes are removed, active sessions end. Verify the person's identity first."
    }
```
- [x] **Step 4:** `npm run test:web && npm run build:web` → grün.
- [x] **Step 5:** `git add src/web Tests/web && git commit -m "feat(web): add account detail and admin actions"`

---

### Task 7 (nur nach ausdrücklicher Zustimmung): Anmeldeverfahren von Administratoren schützen

**Problem:** Ein Administrator mit Passkey, aber ohne 2FA, ist so schwach wie sein Passwort: Wer es kennt, meldet sich an, fügt einen eigenen Passkey hinzu und meldet sich damit „stark“ an. Auch Löschen aller Passkeys mit einer Passwort-Sitzung würde eine reine „Hinzufügen“-Regel umgehen.

**Neue Anforderung (ADDED „Schutz der Anmeldeverfahren von Administratoren“):** Besitzt ein Administratorkonto einen Passkey oder 2FA, MUST das Hinzufügen und Löschen von Passkeys sowie jede Änderung an 2FA eine starke Anmeldung verlangen.

**Folge:** Verliert ein Administrator seinen einzigen Passkey ohne 2FA, kommt er allein nicht mehr zurück. Eine andere Person mit Administratorrolle muss die Rolle entziehen und nach der Neueinrichtung wieder vergeben. Bei nur einem Administrator gibt es keinen Weg über die Oberfläche. **Nicht abgedeckt** bleibt ein Administrator ganz ohne starken Faktor: Wer sein Passwort kennt, kann den ersten Faktor selbst einrichten. Neue Administratoren sollen das deshalb sofort tun.

**Files:**
- Create: `src/Domain/Accounts/FactorProtection.cs`, `src/Api/Security/AdminFactorProtectionFilter.cs`, `Tests/Specs/Features/AdminFaktorschutz.feature`, `Tests/Specs/Steps/FactorProtectionSteps.cs`
- Modify: `src/Api/Endpoints/{PasskeyEndpoints,TwoFactorEndpoints}.cs`, `src/web/src/app/core/error-keys.ts`, `public/i18n/{de,en}.json`, `UserStories/account-authentication.openspec.md`, `Tests/Domain.Tests/AdministrationRuleTests.cs`, `Tests/web/passkeys.section.spec.ts`

- [x] **Step 1:** Requirement samt Scenario in die Spec aufnehmen und im Änderungsprotokoll vermerken:
```markdown
#### Requirement: Schutz der Anmeldeverfahren von Administratoren
Besitzt ein Administratorkonto einen Passkey oder 2FA, MUST das Hinzufügen und Löschen von Passkeys sowie jede Änderung an 2FA eine starke Anmeldung verlangen.

##### Scenario: Passwort allein ändert keine Anmeldeverfahren
- **GIVEN** ein Administrator mit Passkey, der nur mit Passwort angemeldet ist
- **WHEN** er Passkeys oder 2FA ändern will
- **THEN** wird dies abgelehnt und nichts verändert
```
- [x] **Step 2: Failing Tests** – Domain:
```csharp
    [Test]
    [Arguments(true, true, false, true)]
    [Arguments(true, false, true, true)]
    [Arguments(true, false, false, false)]
    [Arguments(false, true, true, false)]
    public async Task AdministratorsWithAStrongFactor_AreProtected(
        bool administrator, bool passkey, bool twoFactor, bool expected) =>
        await Assert.That(FactorProtection.RequiresStrongSignIn(administrator, passkey, twoFactor)).IsEqualTo(expected);
```
`AdminFaktorschutz.feature`
```gherkin
Feature: Schutz der Anmeldeverfahren von Administratoren

  Scenario: Passwort allein ändert keine Anmeldeverfahren
    Given ein Administrator mit Passkey, der nur mit Passwort angemeldet ist
    When er Passkeys und 2FA ändern will
    Then wird jede Änderung wegen fehlender starker Anmeldung abgelehnt
    And er besitzt weiterhin genau einen Passkey ohne 2FA

  Scenario: Gewöhnliche Konten bleiben unberührt
    Given ein gewöhnliches Konto mit Passkey, das nur mit Passwort angemeldet ist
    When es einen weiteren Passkey-Vorgang beginnt
    Then wird der Vorgang angenommen
```
`FactorProtectionSteps.cs`
```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class FactorProtectionSteps : IDisposable
{
    private Actor _actor = null!;
    private readonly List<(HttpStatusCode Status, string? Code)> _results = [];
    private HttpResponseMessage? _response;

    private async Task SignInWithPasswordOnlyAsync()
    {
        (await _actor.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _actor.SignInWithPasswordAsync();
    }

    private async Task<JsonElement> PasskeysAsync() =>
        await (await _actor.Api.GetAsync("/api/auth/passkeys")).Content.ReadFromJsonAsync<JsonElement>();

    [Given("ein Administrator mit Passkey, der nur mit Passwort angemeldet ist")]
    public async Task GivenWeakAdmin()
    {
        _actor = await AdminFixture.NewAdministratorAsync();
        await SignInWithPasswordOnlyAsync();
    }

    [Given("ein gewöhnliches Konto mit Passkey, das nur mit Passwort angemeldet ist")]
    public async Task GivenWeakUser()
    {
        _actor = new Actor();
        await _actor.SetUpAsync();
        await SignInWithPasswordOnlyAsync();
    }

    [When("er Passkeys und 2FA ändern will")]
    public async Task WhenChangesFactors()
    {
        var id = (await PasskeysAsync())[0].GetProperty("id").GetString();
        var responses = new List<HttpResponseMessage>
        {
            await _actor.Api.PostAsync("/api/auth/passkeys/creation-options", new { }),
            await _actor.Api.PostAsync("/api/auth/passkeys/register", new { credentialJson = "{}" }),
            await _actor.Api.DeleteAsync($"/api/auth/passkeys/{id}"),
            await _actor.Api.PostAsync("/api/auth/two-factor/setup", new { }),
            await _actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = "000000" }),
            await _actor.Api.PostAsync("/api/auth/two-factor/disable", new { }),
            await _actor.Api.PostAsync("/api/auth/two-factor/recovery-codes", new { }),
        };
        foreach (var response in responses)
        {
            var body = await response.Content.ReadAsStringAsync();
            _results.Add((response.StatusCode, body.Length == 0 ? null
                : JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetString()));
        }
    }

    [Then("wird jede Änderung wegen fehlender starker Anmeldung abgelehnt")]
    public async Task ThenAllRefused()
    {
        await Assert.That(_results.Count).IsEqualTo(7);
        await Assert.That(_results.All(r =>
            r == (HttpStatusCode.Forbidden, "admin.strong_authentication_required"))).IsTrue();
    }

    [Then("er besitzt weiterhin genau einen Passkey ohne 2FA")]
    public async Task ThenUnchanged()
    {
        await Assert.That((await PasskeysAsync()).GetArrayLength()).IsEqualTo(1);
        var status = await (await _actor.Api.GetAsync("/api/auth/two-factor")).Content.ReadFromJsonAsync<JsonElement>();
        await Assert.That(status.GetProperty("enabled").GetBoolean()).IsFalse();
    }

    [When("es einen weiteren Passkey-Vorgang beginnt")]
    public async Task WhenStartsAnother() =>
        _response = await _actor.Api.PostAsync("/api/auth/passkeys/creation-options", new { });

    [Then("wird der Vorgang angenommen")]
    public async Task ThenAccepted() => await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);

    public void Dispose() => _actor?.Dispose();
}
```
Web, in `passkeys.section.spec.ts`:
```ts
  it('erklärt Administratoren, dass dafür eine starke Anmeldung nötig ist', async () => {
    const { fixture, element, http } = await page();

    await click(fixture, '[data-test="add"]');
    expectPost(http, '/api/auth/passkeys/creation-options')
      .flush({ code: 'admin.strong_authentication_required' }, { status: 403, statusText: 'Forbidden' });
    await advance(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('Passkey oder mit 2FA');
  });
```
- [x] **Step 3:** Tests ausführen → FAIL.
- [x] **Step 4: Implementierung** – `FactorProtection.cs`
```csharp
namespace App.Domain.Accounts;

/// <summary>Sonst könnte das Passwort allein einen neuen starken Faktor einrichten oder den alten entfernen.</summary>
public static class FactorProtection
{
    public static bool RequiresStrongSignIn(bool isAdministrator, bool hasPasskey, bool hasTwoFactor) =>
        isAdministrator && (hasPasskey || hasTwoFactor);
}
```
`AdminFactorProtectionFilter.cs`
```csharp
using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Api.Security;

public sealed class AdminFactorProtectionFilter(ISessionService session, IAdministrationStore store)
    : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (await session.CurrentAsync() is { } current && SignInStrength.IsStrong(current.Method))
            return await next(context);

        var account = await store.FindAsync(context.HttpContext.User.AccountId());
        return account is not null && FactorProtection.RequiresStrongSignIn(
            account.Roles.Contains(AccountRoles.Administrator), account.PasskeyCount > 0, account.TwoFactorEnabled)
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = AdminAccess.WeakSignIn })
            : await next(context);
    }
}
```
In beiden Endpoint-Dateien an die Gruppe `changes` **hinter** den `RecentAuthenticationFilter`: `.AddEndpointFilter<AdminFactorProtectionFilter>()`.

`error-keys.ts`, vor der 400-Auswertung:
```ts
  if (error.status === 403 && error.error?.code === 'admin.strong_authentication_required') {
    return ['errors.admin.strongRequired'];
  }
```
i18n `errors.admin.strongRequired`: DE „Als Administrator änderst du Anmeldeverfahren nur nach einer Anmeldung mit Passkey oder mit 2FA.“, EN “As an administrator you can only change sign-in methods after signing in with a passkey or with 2FA.”
- [x] **Step 5:** `dotnet test --solution App.slnx`, `npm run test:web` → grün.
- [x] **Step 6:** `git add src Tests UserStories && git commit -m "feat(auth): require strong sign-in to change administrator factors"`

---

### Task 8: Verifikation, Angriffsproben, Doku

- [x] **Step 1:** `dotnet build App.slnx` (0 Warnungen), `dotnet test --solution App.slnx` **dreimal**, `npm run test:web`, `npm run build:web`, `npm audit`, `dotnet list App.slnx package --vulnerable --include-transitive`.
- [x] **Step 2: Gegentests** (jeweils kurz ausbauen, Rot beobachten, wiederherstellen):
  1. `pg_advisory_xact_lock` entfernen → Scenario „Letzter Administrator“ mehrfach ausführen. Wird es **nicht** rot, das so im Ergebnis festhalten und die Sperre mit 20 Paaren erneut prüfen.
  2. `RequireAuthorization(AdminAccess.Policy)` entfernen → API-Tests rot.
  3. `AddSignInManager<AccountSignInManager>()` auf `AddSignInManager()` zurücksetzen → `BlockedSessionTests` rot.
  4. `account.Blocked`-Prüfung in der Passkey-Anmeldung entfernen → Scenario „Konto sperren“ rot.
- [x] **Step 3: Proben** gegen `aspire run`, nur Wegwerfkonten:
  - Admin-Routen ohne Antiforgery → 400; ohne Sitzung (mit Token) → 401.
  - Sperren während parallel laufender Anmeldungen (10 Passwort-Anmeldungen und `block` gleichzeitig): Nach 70 Sekunden darf keine der erhaltenen Sitzungen mehr gültig sein.
  - Gesperrtes Konto: Antwortstatus und `code` identisch zu falschem Passwort.
  - Suche mit `%`, `_`, `\`, 10 000 Zeichen, `page` = `-1` und `2147483647` → nie 500.
  - API-Log (`aspire logs api`): weder der Suchbegriff noch Passwörter.
- [x] **Step 4: Erster Administrator beim Start:** mit dem lokalen Volume `Admin__InitialEmail=browsertest@example.test aspire start --non-interactive` (Environment Variable nur für diesen Lauf, nichts Dauerhaftes) → Konto erhält die Rolle; ein zweiter Start ändert nichts.
- [x] **Step 5: Browser:** Menüpunkt nur für Administratoren; Hinweis bei reiner Passwort-Anmeldung; Liste, Suche, Blättern, Detail, jede Aktion samt Dialog per Tastatur (Fokus, Escape); Englisch, dunkel, Handyformat; Konsole. Passkeys dabei nur mit dem in der Testseite eingesetzten Authenticator.
- [x] **Step 6:** README (ersten Administrator einrichten: `dotnet user-secrets set Admin:InitialEmail <adresse> --project src/AppHost`, dann registrieren, bestätigen, Passkey oder 2FA einrichten, neu anmelden), Spec-Task 10 abhaken, ADR 0005 ergänzen (Rolle `User` implizit; Prüfung aus der Datenbank statt Claims; Advisory-Sperre; Sperrprüfung bei der Sitzungsprüfung), Skill `sec-agent` um die Erfahrungen ergänzen, Abweichungen und Ergebnisse unten im Plan notieren.
- [x] **Step 7:** `git add -A && git status` prüfen, dann `git commit -m "docs: record stage 6 results"`

---

## Bewusst nicht in diesem Plan
Ansicht des Protokolls in der Oberfläche, eigene Rollen, Anlegen oder Löschen von Konten, Playwright-E2E und die übergreifende Barrierefreiheitsprüfung (Plan 7).

## Bekannte Restrisiken
- **Ohne Task 7** ist ein Administrator ohne 2FA nur so gut geschützt wie sein Passwort (und sein Postfach), auch wenn er einen Passkey besitzt.
- **Mit und ohne Task 7** kann, wer das Passwort eines Administrators **ohne jeden** starken Faktor kennt, selbst einen einrichten.
- Nach dem Sperren bleiben laufende Sitzungen bis zu 1 Minute für Nicht-Admin-Funktionen nutzbar (Vorgabe der Spec). Admin-Funktionen sind sofort gesperrt.
- Eine Admin-Sitzung, die vor Entzug oder Sperre eine Anfrage begonnen hat, kann lesende Antworten noch erhalten; ändernde Aktionen prüfen innerhalb der Sperre erneut.
- Das Protokoll liegt in derselben Datenbank und ist gegen Personen mit Datenbankzugriff nicht geschützt.
- Die Benachrichtigung wird erst nach der Transaktion eingestellt; fällt die Anwendung genau dazwischen aus, fehlt die Nachricht (keine Outbox, wie bisher).

---

## Abweichungen und Ergebnisse der Ausführung (2026-11-25)
- Task 7 (Schutz der Anmeldeverfahren) wurde freigegeben und umgesetzt.
- **Plan-Fehler korrigiert:** Die AppHost-Datei heißt `src/AppHost/Program.cs`; in `AdminSteps` waren zwei Nullable-Typen falsch.
- **Gegentest 1 zunächst wirkungslos:** Ohne `pg_advisory_xact_lock` blieb „Letzter Administrator“ 3 von 3 Läufen grün. Mit gemeinsam abgeschickten Anfragen ist es ohne Sperre 5 von 5 Läufen rot (beide Entzüge gelingen) und mit Sperre 3 von 3 grün. Das Scenario wurde entsprechend geschärft. Gegentests 2–4 waren sofort rot.
- **Älterer Sicherheitsfehler gefunden und behoben (seit Plan 2):** Scheiterte ein Handler, stand die Nachricht samt Passwort im API-Log. Betroffen waren alle Nachrichten mit Inhalt, auch Mails mit Links. Frühere Log-Prüfungen hatten nur erfolgreiche Anfragen erfasst. Jetzt geben Nachrichten nur ihren Typnamen aus (`MessageLoggingTests`); live nachgeprüft.
- **500 durch Nullzeichen** in `confirm-email`, `reset-password` (älter, anonym) und Suche: behoben.
- **Veralteter Sperrstatus bei der Anmeldung:** Bei paralleler Sperrung konnten auch nachfolgende Anmeldungen noch eine kurzlebige Sitzung erhalten. Jetzt wird nach der Kontosperre neu gelesen (Probe: 7 Anmeldungen vor, 3 nach der Sperre abgewiesen; nach 75 s keine Sitzung mehr gültig).
- **Barrierefreiheit:** Fokusverlust nach Admin-Aktionen und per Tastatur nicht scrollbare Tabelle behoben.
- Erster Administrator beim Start mit lokalem Volume geprüft; ein zweiter Start änderte nichts. Das lokale Testkonto `browsertest@example.test` bleibt Administrator (2FA wieder aus).
- Die zwei `fail`-Einträge im API-Log nach den Proben stammen von absichtlich fehlerhaftem JSON (400, Development).
- **Browserprüfung** mit 2FA statt Passkey als starker Anmeldung. Blättern über mehrere Seiten nur automatisiert geprüft (lokal genau 20 Konten).
- **Offen:** Startbundle rund 714 kB (Budget 500 kB); kein unabhängiges Review; kein Test mit echtem Authenticator.

