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
        await Assert.That(Enum.Parse<AccountMailKind>("InitialAdministratorGranted")).IsEqualTo((AccountMailKind)15);
        await Assert.That(Enum.Parse<AccountMailKind>("SignedOutEverywhere")).IsEqualTo((AccountMailKind)16);
    }
}
