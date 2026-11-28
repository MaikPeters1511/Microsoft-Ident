using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class LockoutMailTests
{
    /// <summary>Speichern dauert ewig; Vormerken ist sofort fertig.</summary>
    private sealed class SlowStorage : IMailOutbox
    {
        private readonly TaskCompletionSource _never = new();
        public List<AccountMail> Deferred { get; } = [];
        public Task QueueAsync(AccountMail mail) => _never.Task;

        public Task DeferAsync(AccountMail mail)
        {
            Deferred.Add(mail);
            return Task.CompletedTask;
        }
    }

    // Nur ein vorhandenes Konto löst die Nachricht aus. Wartete die Anfrage auf das Speichern, verriete ihre Dauer es.
    [Test]
    public async Task SlowStorage_DoesNotDelayTheLockingSignIn()
    {
        var accounts = new FakeAccounts();
        accounts.Add("a@example.test", "ein-langes-passwort", confirmed: true);
        var outbox = new SlowStorage();
        var account = (await accounts.FindByIdAsync("a@example.test"))!;
        Task<(bool, bool)> Fail() => CredentialGate.TryAsync(account, () => Task.FromResult(false),
            resetFailuresOnSuccess: false, accounts, outbox, Slots.None);
        for (var i = 0; i < 4; i++) await Fail();

        var locking = Fail();
        var finished = await Task.WhenAny(locking, Task.Delay(TimeSpan.FromSeconds(2)));

        await Assert.That(finished).IsSameReferenceAs((Task)locking);
        await Assert.That(outbox.Deferred.Single().Kind).IsEqualTo(AccountMailKind.LockedOut);
    }

    [Test]
    public async Task DeferredMail_IsQueuedAfterwards()
    {
        var outbox = new RecordingOutbox();
        var mail = new AccountMail(AccountMailKind.LockedOut, "a@example.test", "de");

        await DeferredMailHandler.Handle(new(mail), outbox);

        await Assert.That(outbox.Sent.Single()).IsEqualTo(mail);
    }
}
