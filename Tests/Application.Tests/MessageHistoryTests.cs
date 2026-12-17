using System.Text.Json;
using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Tests;

public class MessageHistoryTests
{
    private const string Address = "a@example.test";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));

    private readonly FakeAccounts _accounts = new();
    private readonly CountingSender _sender = new();
    private readonly History _history = new();

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class CountingSender : IMailSender
    {
        public int Sent { get; private set; }

        public Task SendAsync(string to, string subject, string body, CancellationToken ct)
        {
            Sent++;
            return Task.CompletedTask;
        }
    }

    private sealed class History : IMessageHistory
    {
        public List<(string AccountId, AccountMailKind Kind, DateTimeOffset At)> Entries { get; } = [];
        public bool Fails { get; set; }

        public Task RecordAsync(string accountId, AccountMailKind kind, DateTimeOffset at)
        {
            if (Fails) throw new InvalidOperationException("Datenbank nicht erreichbar");
            Entries.Add((accountId, kind, at));
            return Task.CompletedTask;
        }
    }

    private Task<RecordMessageHistory?> Deliver(AccountMail mail) => AccountMailHandler.Handle(mail, _sender, _accounts, _accounts,
        Url, new FixedTime(), new AccountDeletionTests.FakeDeletions(new FakeAdministration()), default);

    private Task Record(RecordMessageHistory command) =>
        RecordMessageHistoryHandler.Handle(command, _accounts, _history, new FixedTime());

    [Test]
    public async Task DeliveredMessage_ProducesAHistoryEntry_WithoutTouchingTheDatabase()
    {
        // Die Zustellung selbst fragt nichts ab: Scheitert die Datenbank, soll sie dadurch nicht erneut versendet werden.
        var follow = await Deliver(new(AccountMailKind.PasswordChanged, Address, "de"));

        await Assert.That(_sender.Sent).IsEqualTo(1);
        await Assert.That(follow).IsNotNull();
        await Assert.That(_accounts.Lookups).IsEqualTo(0);
    }

    [Test]
    public async Task AccountDeleted_LeavesNoEntry() =>
        await Assert.That(await Deliver(new(AccountMailKind.AccountDeleted, Address, "de"))).IsNull();

    [Test]
    public async Task Entry_BelongsToTheAccount_FoundByIdentifier()
    {
        _accounts.Add(Address, "ein-langes-passwort", confirmed: true);

        await Record(new(Address, "irgendwer@example.test", AccountMailKind.TwoFactorEnabled));

        await Assert.That(_history.Entries.Single()).IsEqualTo((Address, AccountMailKind.TwoFactorEnabled, Now));
    }

    [Test]
    public async Task Entry_BelongsToTheAccount_FoundByAddress()
    {
        _accounts.Add(Address, "ein-langes-passwort", confirmed: true);

        await Record(new(null, Address, AccountMailKind.PasswordChanged));

        await Assert.That(_history.Entries.Single().AccountId).IsEqualTo(Address);
    }

    [Test]
    [Arguments("gibt-es-nicht@example.test")]
    [Arguments("keine-adresse")]
    [Arguments("")]
    public async Task UnknownRecipient_LeavesNoEntry(string address)
    {
        await Record(new(null, address, AccountMailKind.PasswordChanged));

        await Assert.That(_history.Entries).IsEmpty();
    }

    // "Vermerken scheitert": Die Nachricht gilt als zugestellt und wird nicht erneut versendet.
    [Test]
    public async Task FailingHistory_FailsOnlyItself_NeverTheDelivery()
    {
        _accounts.Add(Address, "ein-langes-passwort", confirmed: true);
        _history.Fails = true;

        var follow = await Deliver(new(AccountMailKind.PasswordChanged, Address, "de"));
        await Assert.That(() => Record(follow!)).Throws<InvalidOperationException>();

        await Assert.That(_sender.Sent).IsEqualTo(1); // genau einmal versendet, nicht wiederholt
    }

    [Test]
    public async Task Command_RevealsNothing_WhenWrittenToALog()
    {
        var text = new RecordMessageHistory("konto-geheim", "adresse@example.test", AccountMailKind.PasswordChanged).ToString();

        await Assert.That(text).DoesNotContain("konto-geheim");
        await Assert.That(text).DoesNotContain("adresse@example.test");
    }

    // Der Verlauf nimmt nur Konto, Art und Zeitpunkt auf: Das schreibt schon die Schnittstelle vor.
    [Test]
    public async Task History_Interface_AcceptsOnlyAccountKindAndTime()
    {
        var parameters = typeof(IMessageHistory).GetMethod(nameof(IMessageHistory.RecordAsync))!.GetParameters()
            .Select(p => p.ParameterType).ToArray();

        await Assert.That(parameters).IsEquivalentTo([typeof(string), typeof(AccountMailKind), typeof(DateTimeOffset)]);
        await Assert.That(JsonSerializer.Serialize(new History().Entries)).IsEqualTo("[]");
    }
}
