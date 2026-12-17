using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Tests;

public class AccountMailHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));
    private readonly FakeAccounts _accounts = new();
    private readonly StubSender _sender = new();

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StubSender : IMailSender
    {
        public Exception? Failure { get; set; }
        public List<string> Bodies { get; } = [];

        public Task SendAsync(string to, string subject, string body, CancellationToken ct)
        {
            if (Failure is not null) throw Failure;
            Bodies.Add(body);
            return Task.CompletedTask;
        }
    }

    private Task Send(AccountMailKind kind, string? accountId = "a@example.test", TimeSpan? age = null,
        CancellationToken ct = default) =>
        AccountMailHandler.Handle(new(kind, "a@example.test", "de", accountId, AcceptedAt: Now - (age ?? TimeSpan.Zero)),
            _sender, _accounts, _accounts, Url, new FixedTime(Now), new AccountDeletionTests.FakeDeletions(new FakeAdministration()), ct);

    [Test]
    [Arguments(AccountMailKind.Confirmation, false, "/confirm-email?accountId=a%40example.test&token=tok")]
    [Arguments(AccountMailKind.PasswordReset, true, "/reset-password?accountId=a%40example.test&token=reset-tok")]
    public async Task Link_IsCreatedWhenSending(AccountMailKind kind, bool confirmed, string expected)
    {
        _accounts.Add("a@example.test", "ein-langes-passwort", confirmed);

        await Send(kind);

        await Assert.That(_sender.Bodies.Single()).Contains("https://app.test" + expected);
    }

    [Test]
    [Arguments(AccountMailKind.Confirmation, "a@example.test", true)]
    [Arguments(AccountMailKind.Confirmation, "weg@example.test", false)]
    [Arguments(AccountMailKind.PasswordReset, "weg@example.test", false)]
    [Arguments(AccountMailKind.PasswordReset, null, false)]
    public async Task ObsoleteLinkMail_IsDroppedSilently(AccountMailKind kind, string? accountId, bool confirmed)
    {
        _accounts.Add("a@example.test", "ein-langes-passwort", confirmed);

        await Send(kind, accountId);

        await Assert.That(_sender.Bodies).IsEmpty();
    }

    [Test]
    public async Task OtherMail_NeedsNoAccount()
    {
        await Send(AccountMailKind.PasswordChanged, accountId: null);

        await Assert.That(_sender.Bodies).HasSingleItem();
    }

    [Test]
    public async Task Failure_WithinTheWindow_IsDeferred()
    {
        _sender.Failure = new TimeoutException("geheim");

        var error = await Assert.ThrowsAsync<DeliveryDeferredException>(
            () => Send(AccountMailKind.PasswordChanged, age: TimeSpan.FromHours(23.9)));

        await Assert.That(error!.Message).DoesNotContain("geheim");
    }

    [Test]
    public async Task AfterTheWindow_DeliveryFails()
    {
        _sender.Failure = new TimeoutException("geheim");

        var error = await Assert.ThrowsAsync<DeliveryFailedException>(
            () => Send(AccountMailKind.PasswordChanged, age: TimeSpan.FromHours(24)));

        await Assert.That(error!.Message).Contains("TimeoutException").And.DoesNotContain("geheim");
    }

    // Der gespeicherte Fehlertext stammt von der Anwendung, nie vom Mailserver.
    [Test]
    public async Task Rejection_FailsAtOnce_WithoutServerText()
    {
        _sender.Failure = new MailRejectedException(550, new InvalidOperationException("550 geheim a@example.test"));

        var error = await Assert.ThrowsAsync<DeliveryFailedException>(() => Send(AccountMailKind.PasswordChanged));

        await Assert.That(error!.Message).Contains("550").And.DoesNotContain("geheim").And.DoesNotContain("@");
    }

    [Test]
    public async Task Cancellation_ByTheHost_StaysACancellation()
    {
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();
        _sender.Failure = new OperationCanceledException(stopping.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Send(AccountMailKind.PasswordChanged, ct: stopping.Token));
    }
}
