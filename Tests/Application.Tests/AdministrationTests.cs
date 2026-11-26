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
    private readonly FakePasskeys _passkeys = new();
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
            new FakeSecondFactor(_accounts), _passkeys, _outbox, _url);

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
    public async Task TwoFactorOfAnAdministratorWithoutPasskey_CannotBeReset()
    {
        var target = _store.Accounts[Target];
        target.IsAdministrator = target.TwoFactor = true;
        target.Passkeys = 0;

        await Assert.That(await ChangeAsync(AdminAction.ResetTwoFactor))
            .IsEqualTo(ChangeAccountStatus.TargetLastFactor);
        await Assert.That(_outbox.Sent).IsEmpty();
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

    // PostgreSQL nimmt keine Nullzeichen an; die Suche darf daran nicht scheitern.
    [Test]
    public async Task Search_DropsControlCharacters()
    {
        await SearchAccountsHandler.Handle(new("ma\0x\r\n", 1), _store);

        await Assert.That(_store.LastSearch.Search).IsEqualTo("max");
    }

    private Task EnsureAsync(string? configured) => EnsureInitialAdministratorHandler.Handle(
        new(), InitialAdministrator.From(configured), _accounts, _store, _passkeys, _outbox);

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
    public async Task InitialAdministrator_IsNotified_WithTheSignInMethods()
    {
        _store.Accounts[Admin].IsAdministrator = false;
        _passkeys.Seed("Beliebiger Name");

        await EnsureAsync(Target);

        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Kind).IsEqualTo(AccountMailKind.InitialAdministratorGranted);
        await Assert.That(mail.To).IsEqualTo(Target);
        await Assert.That(mail.Factors!.PasskeysAdded.Count).IsEqualTo(1);
    }

    // Wer nur das Passwort hat, kann bei einem Administrator keine Anmeldeverfahren ändern.
    // "Entferne es" wäre deshalb eine Anleitung, die nicht funktioniert.
    [Test]
    [Arguments(AccountMailKind.AdministratorGranted, "de", "sperrt oder dir die Rolle entzieht")]
    [Arguments(AccountMailKind.AdministratorGranted, "en", "block your account or remove your role")]
    [Arguments(AccountMailKind.InitialAdministratorGranted, "de", "an den Betrieb der Anwendung")]
    [Arguments(AccountMailKind.InitialAdministratorGranted, "en", "the operator of the application")]
    public async Task GrantMail_GivesAdviceThatWorks_ForUnknownSignInMethods(
        AccountMailKind kind, string language, string advice)
    {
        var (subject, body) = MailTexts.Render(new(kind, Target, language, null, new([DateTimeOffset.UnixEpoch], false)));

        await Assert.That(body).Contains(advice);
        await Assert.That(body).Contains("Passkeys: 1");
        await Assert.That(body).DoesNotContain("Kennst du eines nicht, entferne es");
        await Assert.That(body).DoesNotContain("do not recognize one, remove it");
        if (kind == AccountMailKind.InitialAdministratorGranted)
            await Assert.That(subject).IsEqualTo(language == "de"
                ? "Du bist der erste Administrator" : "You are the first administrator");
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
    public async Task Grant_WithoutSecondFactor_IsRefused()
    {
        _store.Accounts[Target].Passkeys = 0;

        await Assert.That(await ChangeAsync(AdminAction.GrantAdministrator))
            .IsEqualTo(ChangeAccountStatus.NoStrongFactor);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsFalse();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task GrantMail_NamesTheExistingSignInMethods()
    {
        _passkeys.Seed("Beliebiger Name");

        await ChangeAsync(AdminAction.GrantAdministrator);

        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Factors!.PasskeysAdded.Count).IsEqualTo(1);
        var (_, body) = MailTexts.Render(mail);
        await Assert.That(body).Contains("Passkeys: 1");
        await Assert.That(body).DoesNotContain("Beliebiger Name");
    }

    [Test]
    public async Task InitialAdministrator_NeedsASecondFactor()
    {
        _store.Accounts[Admin].IsAdministrator = false;
        _store.Accounts[Target].Passkeys = 0;

        await EnsureAsync(Target);

        await Assert.That(_store.Accounts[Target].IsAdministrator).IsFalse();
        await Assert.That(_store.Records).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public void InvalidConfiguration_FailsLoudly() =>
        Assert.Throws<InvalidOperationException>(() => InitialAdministrator.From("kein-at-zeichen"));
}
