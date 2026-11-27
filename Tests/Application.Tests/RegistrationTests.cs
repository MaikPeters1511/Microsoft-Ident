using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class RegistrationTests
{
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly MailQuota _quota = new(TimeProvider.System);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));

    private readonly RecordingRegistrations _queue = new();

    private Task<RegisterAccountResult> Accept(string email, string password = "ein-langes-passwort", string theme = "Dark") =>
        RegisterAccountHandler.Handle(new(email, password, "en", theme), _accounts, _queue);

    private Task CompleteAsync(CompleteRegistration registration) =>
        CompleteRegistrationHandler.Handle(registration, _accounts, _outbox, Url, _quota);

    /// <summary>Beide Schritte nacheinander, wie in der Anwendung.</summary>
    private async Task<RegisterAccountResult> Register(string email, string password = "ein-langes-passwort")
    {
        var queued = _queue.Items.Count;
        var result = await Accept(email, password);
        if (_queue.Items.Count > queued) await CompleteAsync(_queue.Items[^1]);
        return result;
    }

    [Test]
    [Arguments("sunset", ColorTheme.Sunset)]
    [Arguments(null, ColorTheme.Aurora)]
    [Arguments("neon", ColorTheme.Aurora)]
    [Arguments("3", ColorTheme.Aurora)]
    public async Task QueuedRegistration_CarriesTheChosenColorTheme(string? code, ColorTheme expected)
    {
        await RegisterAccountHandler.Handle(
            new("neu@example.test", "ein-langes-passwort", "de", "system", code), _accounts, _queue);

        await Assert.That(_queue.Items.Single().ColorTheme).IsEqualTo(expected);
    }

    // Die Antwort darf nicht davon abhängen, ob die Adresse vergeben ist: Vorher wird nichts nachgeschlagen.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ValidRegistration_IsAcceptedAndQueued_WithoutLookingUpTheAddress(bool taken)
    {
        if (taken) _accounts.Add("da@example.test", "ein-langes-passwort", confirmed: true);

        var result = await Accept("da@example.test");

        await Assert.That(result is RegistrationAccepted).IsTrue();
        await Assert.That(_accounts.Lookups).IsEqualTo(0);
        await Assert.That(_queue.Items.Count).IsEqualTo(1);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    [Arguments("Dark", Theme.Dark)]
    [Arguments("gibt-es-nicht", Theme.System)]
    [Arguments("7", Theme.System)]
    public async Task QueuedRegistration_CarriesCheckedValues(string theme, Theme expected)
    {
        await Accept("  Neu@Example.test ", theme: theme);

        var queued = _queue.Items.Single();
        EmailAddress.TryCreate("  Neu@Example.test ", out var address);
        await Assert.That(queued.Email).IsEqualTo(address);
        await Assert.That(queued.Language.Code).IsEqualTo("en");
        await Assert.That(queued.Theme).IsEqualTo(expected);
    }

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
        await Assert.That(_accounts.Lookups).IsEqualTo(0);
        await Assert.That(_queue.Items).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Resend_OnlySendsForUnconfirmedAccount()
    {
        await Register("offen@example.test");
        _outbox.Sent.Clear();

        await ResendConfirmationHandler.Handle(new("unbekannt@example.test"), _accounts, _outbox, Url, _quota);
        await Assert.That(_outbox.Sent).IsEmpty();

        await ResendConfirmationHandler.Handle(new("offen@example.test"), _accounts, _outbox, Url, _quota);
        await Assert.That(_outbox.Sent.Count).IsEqualTo(1);

        _accounts.MarkConfirmed("offen@example.test");
        await ResendConfirmationHandler.Handle(new("offen@example.test"), _accounts, _outbox, Url, _quota);
        await Assert.That(_outbox.Sent.Count).IsEqualTo(1);
    }

    [Test]
    public async Task RepeatedAnonymousRequests_SendOnlyThreeMailsOfAKind()
    {
        await Register("oft@example.test");
        for (var i = 0; i < 5; i++) await Register("oft@example.test");
        for (var i = 0; i < 5; i++)
            await ResendConfirmationHandler.Handle(new("oft@example.test"), _accounts, _outbox, Url, _quota);

        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.AlreadyRegistered)).IsEqualTo(3);
        // Die Nachricht der Registrierung selbst zählt mit.
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.Confirmation)).IsEqualTo(3);
    }
}
