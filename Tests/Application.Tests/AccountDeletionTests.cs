using System.Text.Json;
using App.Application.Abstractions;
using App.Application.Features.Account;
using App.Application.Features.Mail;
using App.Application.Features.Session;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class AccountDeletionTests
{
    private const string A = "a@example.test";
    private const string B = "b@example.test";
    private const string Password = "ein-langes-passwort";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly PublicUrl Url = new(new Uri("https://app.test"));

    private readonly FakeAccounts _accounts = new();
    private readonly FakeAdministration _administration = new();
    private readonly FakeDeletions _deletions;
    private readonly RecordingOutbox _outbox = new();
    private readonly FakeTime _time = new(Now);

    public AccountDeletionTests() => _deletions = new(_administration);

    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed class FakeDeletions(FakeAdministration administration) : IAccountDeletionStore
    {
        public Dictionary<string, DeletionRequest> Requests { get; } = [];

        public Task<DeletionRequest?> CurrentAsync(string accountId) =>
            Task.FromResult(Requests.GetValueOrDefault(accountId));

        public async Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now)
        {
            await Task.Yield();
            if (administration.Accounts.TryGetValue(accountId, out var account)) account.DeletionPending = true;
            return Requests[accountId] = new(Guid.NewGuid(), now, AccountDeletion.DueAt(now));
        }

        public Task<bool> CancelAsync(string accountId, Guid deletionId)
        {
            if (!Requests.TryGetValue(accountId, out var current) || current.Id != deletionId) return Task.FromResult(false);
            Requests.Remove(accountId);
            if (administration.Accounts.TryGetValue(accountId, out var account)) account.DeletionPending = false;
            return Task.FromResult(true);
        }

        public string CreateCancelToken(string accountId, DeletionRequest request) => $"{accountId}|{request.Id:N}";

        public Guid? ReadCancelToken(string accountId, string token) =>
            token.Split('|') is [var account, var id] && account == accountId && Guid.TryParseExact(id, "N", out var parsed)
                ? parsed : null;

        public Task<IReadOnlyList<DueDeletion>> DueAsync(DateTimeOffset now) => throw new NotSupportedException();
        public Task DeleteAsync(string accountId) => throw new NotSupportedException();
        public Task<DeletionReport> ReportAsync(DateTimeOffset now) => throw new NotSupportedException();
    }

    private void Given(string id, bool administrator = false, bool pending = false)
    {
        _accounts.Add(id, Password, confirmed: true);
        _administration.Add(id, a => { a.IsAdministrator = administrator; a.DeletionPending = pending; });
    }

    private Task<RequestAccountDeletionStatus> Request(string id) =>
        RequestAccountDeletionHandler.Handle(new(id), _accounts, _administration, _deletions, _outbox, _time);

    private Task<CancelAccountDeletionStatus> Cancel(string id, string? token, string? password = Password) =>
        CancelAccountDeletionHandler.Handle(new(id, token, password), _accounts, _accounts, _administration, _deletions,
            _outbox, Slots.None);

    private string TokenFor(string id) => _deletions.CreateCancelToken(id, _deletions.Requests[id]);

    [Test]
    public async Task Request_QueuesTheMessage_WithTheDueDate()
    {
        Given(A);

        var status = await Request(A);

        await Assert.That(status).IsEqualTo(RequestAccountDeletionStatus.Requested);
        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Kind).IsEqualTo(AccountMailKind.DeletionRequested);
        await Assert.That(mail.To).IsEqualTo(A);
        await Assert.That(mail.LanguageCode).IsEqualTo("de");
        await Assert.That(mail.DueAt).IsEqualTo(Now.AddDays(14));
        await Assert.That(_deletions.Requests.ContainsKey(A)).IsTrue();
    }

    [Test]
    public async Task SecondRequest_KeepsTheFirstDueDate()
    {
        Given(A);
        await Request(A);
        _time.Now = Now.AddDays(5);

        await Request(A);

        await Assert.That(_deletions.Requests[A].DueAt).IsEqualTo(Now.AddDays(14));
        await Assert.That(_outbox.Sent).Count().IsEqualTo(1);
    }

    [Test]
    public async Task UnknownAccount_IsNotFound()
    {
        await Assert.That(await Request("gibt-es-nicht")).IsEqualTo(RequestAccountDeletionStatus.NotFound);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task LastAdministrator_IsRefused()
    {
        Given(A, administrator: true);

        await Assert.That(await Request(A)).IsEqualTo(RequestAccountDeletionStatus.LastAdministrator);
        await Assert.That(_deletions.Requests).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task AnotherAdministrator_AllowsTheRequest()
    {
        Given(A, administrator: true);
        Given(B, administrator: true);

        await Assert.That(await Request(A)).IsEqualTo(RequestAccountDeletionStatus.Requested);
    }

    [Test]
    public async Task AdministratorInTheDeletionPeriod_DoesNotCount()
    {
        Given(A, administrator: true, pending: true);
        Given(B, administrator: true);

        await Assert.That(await Request(B)).IsEqualTo(RequestAccountDeletionStatus.LastAdministrator);
    }

    [Test]
    public async Task TwoAdministrators_RequestingTogether_LeaveOne()
    {
        Given(A, administrator: true);
        Given(B, administrator: true);

        var results = await Task.WhenAll(Request(A), Request(B));

        await Assert.That(results.Count(r => r == RequestAccountDeletionStatus.Requested)).IsEqualTo(1);
        await Assert.That(results.Count(r => r == RequestAccountDeletionStatus.LastAdministrator)).IsEqualTo(1);
    }

    [Test]
    public async Task Cancel_WithLinkAndPassword_RestoresTheAccount()
    {
        Given(A);
        await Request(A);
        _outbox.Sent.Clear();

        var status = await Cancel(A, TokenFor(A));

        await Assert.That(status).IsEqualTo(CancelAccountDeletionStatus.Cancelled);
        await Assert.That(_deletions.Requests).IsEmpty();
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.DeletionCancelled);
    }

    [Test]
    public async Task Cancel_WithWrongPassword_KeepsTheRequest_AndCountsTheFailure()
    {
        Given(A);
        await Request(A);

        var status = await Cancel(A, TokenFor(A), "falsches-passwort-1");

        await Assert.That(status).IsEqualTo(CancelAccountDeletionStatus.WrongPassword);
        await Assert.That(_deletions.Requests.ContainsKey(A)).IsTrue();
        await Assert.That(_accounts.Failures(A)).IsEqualTo(1);
    }

    [Test]
    public async Task Cancel_Link_UsedTwice_IsRejected()
    {
        Given(A);
        await Request(A);
        var token = TokenFor(A);
        await Cancel(A, token);

        await Assert.That(await Cancel(A, token)).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
    }

    [Test]
    public async Task Cancel_Link_OfANewerRequest_RejectsTheOlderLink()
    {
        Given(A);
        await Request(A);
        var old = TokenFor(A);
        await Cancel(A, old);
        await Request(A);

        await Assert.That(await Cancel(A, old)).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
        await Assert.That(_deletions.Requests.ContainsKey(A)).IsTrue();
    }

    [Test]
    [Arguments("kaputt")]
    [Arguments("")]
    [Arguments(null)]
    public async Task Cancel_BrokenToken_IsRejected(string? token)
    {
        Given(A);
        await Request(A);

        await Assert.That(await Cancel(A, token)).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
        await Assert.That(_deletions.Requests.ContainsKey(A)).IsTrue();
    }

    [Test]
    public async Task Cancel_TokenOfAnotherAccount_IsRejected()
    {
        Given(A);
        Given(B);
        await Request(A);
        await Request(B);

        await Assert.That(await Cancel(A, TokenFor(B))).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
    }

    [Test]
    public async Task Cancel_WithoutARequest_IsInvalidLink_AndRevealsNothing()
    {
        Given(A);

        await Assert.That(await Cancel(A, "irgendwas")).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
        await Assert.That(await Cancel("gibt-es-nicht", "irgendwas")).IsEqualTo(CancelAccountDeletionStatus.InvalidLink);
    }

    [Test]
    public async Task SignIn_InTheDeletionPeriod_IsDenied_LikeABlockedAccount()
    {
        Given(A);
        _accounts.SetDeletionDue(A, Now.AddDays(14));

        var outcome = await SignInWithPasswordHandler.Handle(
            new(A, Password), _accounts, _accounts, _outbox, new FakeUnknownSignIns(_accounts), Slots.None);

        await Assert.That(outcome is SignInDenied).IsTrue();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Mail_Link_IsBuiltAtDelivery_AndNotStored()
    {
        Given(A);
        await Request(A);
        var mail = _outbox.Sent.Single();
        var sender = new CapturingSender();

        await AccountMailHandler.Handle(mail, sender, _accounts, _accounts, Url, _time, _deletions, default);

        await Assert.That(JsonSerializer.Serialize(mail)).DoesNotContain("cancel-deletion");
        await Assert.That(JsonSerializer.Serialize(mail)).DoesNotContain(_deletions.Requests[A].Id.ToString("N"));
        await Assert.That(sender.Bodies.Single()).Contains(
            "https://app.test/cancel-deletion?accountId=a%40example.test&token=" + Uri.EscapeDataString(TokenFor(A)));
    }

    [Test]
    public async Task Mail_IsDropped_WhenTheRequestIsGone()
    {
        Given(A);
        await Request(A);
        var mail = _outbox.Sent.Single();
        await Cancel(A, TokenFor(A));
        var sender = new CapturingSender();

        await AccountMailHandler.Handle(mail, sender, _accounts, _accounts, Url, _time, _deletions, default);

        await Assert.That(sender.Bodies).IsEmpty();
    }

    [Test]
    [Arguments("de", "gelöscht", "widerrufe")]
    [Arguments("en", "deleted", "cancel")]
    public async Task Mail_Texts_NameDateAndWayBack(string language, string subjectPart, string advice)
    {
        var due = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        var (subject, body) = MailTexts.Render(
            new(AccountMailKind.DeletionRequested, A, language, A, DueAt: due), "https://app.test/cancel-deletion?x=1");

        await Assert.That(subject).Contains(subjectPart);
        await Assert.That(body).Contains("2026-12-31");
        await Assert.That(body).Contains("https://app.test/cancel-deletion?x=1");
        await Assert.That(body).Contains(advice);
    }

    [Test]
    [Arguments(AccountMailKind.DeletionCancelled)]
    [Arguments(AccountMailKind.AccountDeleted)]
    public async Task Mail_OtherKinds_HaveNoLink_AndNoAccountData(AccountMailKind kind)
    {
        foreach (var language in new[] { "de", "en" })
        {
            var (subject, body) = MailTexts.Render(new(kind, A, language));
            await Assert.That(subject).IsNotEmpty();
            await Assert.That(body).DoesNotContain("http");
            await Assert.That(body).DoesNotContain(A);
        }
    }

    // Gespeicherte Nachrichten tragen die Zahl der Art; neue Arten kommen ans Ende.
    [Test]
    public async Task StoredKinds_KeepTheirNumbers()
    {
        await Assert.That(Enum.Parse<AccountMailKind>("SignedOutEverywhere")).IsEqualTo((AccountMailKind)16);
        await Assert.That(Enum.Parse<AccountMailKind>("DeletionRequested")).IsEqualTo((AccountMailKind)17);
        await Assert.That(Enum.Parse<AccountMailKind>("DeletionCancelled")).IsEqualTo((AccountMailKind)18);
        await Assert.That(Enum.Parse<AccountMailKind>("AccountDeleted")).IsEqualTo((AccountMailKind)19);
    }

    private sealed class CapturingSender : IMailSender
    {
        public List<string> Bodies { get; } = [];

        public Task SendAsync(string to, string subject, string body, CancellationToken ct)
        {
            Bodies.Add(body);
            return Task.CompletedTask;
        }
    }
}
