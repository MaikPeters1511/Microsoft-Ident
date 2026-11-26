using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Recovery;

namespace App.Application.Tests;

public class RecoveryTests
{
    private const string Old = "ein-langes-passwort";
    private const string New = "ein-neues-langes-passwort";
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly MailQuota _quota = new(TimeProvider.System);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));

    private Task Request(string email) =>
        RequestPasswordResetHandler.Handle(new(email), _accounts, _accounts, _outbox, Url, _quota);

    private Task<PasswordResetOutcome> Reset(string? accountId, string? token, string? password) =>
        ResetPasswordHandler.Handle(new(accountId, token, password), _accounts, _outbox);

    [Test]
    [Arguments("unbekannt@example.test")]
    [Arguments("keine-adresse")]
    public async Task Request_SendsNothing_WithoutAccount(string email)
    {
        await Request(email);

        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task RepeatedRequests_SendOnlyThreeLinks()
    {
        _accounts.Add("a@example.test", Old, confirmed: true);

        for (var i = 0; i < 5; i++) await Request("a@example.test");

        await Assert.That(_outbox.Sent.Count).IsEqualTo(3);
    }

    // So holt der Inhaber des Postfachs eine fremd vorab belegte Adresse zurück.
    [Test]
    public async Task UnconfirmedAccount_CanBeRecovered_AndBecomesConfirmed()
    {
        _accounts.Add("offen@example.test", Old, confirmed: false);

        await Request("offen@example.test");
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.PasswordReset);

        await Reset("offen@example.test", "reset-tok", New);
        await Assert.That((await _accounts.FindByIdAsync("offen@example.test"))!.Confirmed).IsTrue();
    }

    [Test]
    public async Task Request_SendsLink_ForConfirmedAccount()
    {
        _accounts.Add("a@example.test", Old, confirmed: true);

        await Request("a@example.test");

        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Kind).IsEqualTo(AccountMailKind.PasswordReset);
        await Assert.That(mail.Link)
            .IsEqualTo("https://app.test/reset-password?accountId=a%40example.test&token=reset-tok");
    }

    [Test]
    public async Task Reset_ChangesPassword_AndNotifiesOwner()
    {
        _accounts.Add("a@example.test", Old, confirmed: true);

        var outcome = await Reset("a@example.test", "reset-tok", New);

        await Assert.That(outcome.Status).IsEqualTo(PasswordResetStatus.Succeeded);
        await Assert.That(_accounts.PasswordOf("a@example.test")).IsEqualTo(New);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.PasswordChanged);
    }

    [Test]
    [Arguments("a@example.test", "falsch", New, PasswordResetStatus.InvalidLink)]
    [Arguments("a@example.test", "reset-tok", "kurz", PasswordResetStatus.InvalidPassword)]
    [Arguments(null, "reset-tok", New, PasswordResetStatus.InvalidLink)]
    [Arguments("a@example.test", "", New, PasswordResetStatus.InvalidLink)]
    public async Task Reset_Rejected_ChangesNothing(string? id, string? token, string password, PasswordResetStatus expected)
    {
        _accounts.Add("a@example.test", Old, confirmed: true);

        var outcome = await Reset(id, token, password);

        await Assert.That(outcome.Status).IsEqualTo(expected);
        await Assert.That(_accounts.PasswordOf("a@example.test")).IsEqualTo(Old);
        await Assert.That(_outbox.Sent).IsEmpty();
    }
}
