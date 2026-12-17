using App.Application.Abstractions;
using App.Application.Features.Account;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class DeletionProcessingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeAdministration _administration = new();
    private readonly Store _store = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly Pending _pending;

    public DeletionProcessingTests() => _pending = new(_store);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Hält die Reihenfolge der Aufrufe fest und lässt sich zum Scheitern bringen.</summary>
    private sealed class Store : IAccountDeletionStore
    {
        public Dictionary<string, (DateTimeOffset Due, string Email, bool Administrator)> Accounts { get; } = [];
        public List<string> Calls { get; } = [];
        public HashSet<string> Failing { get; } = [];

        public Task<IReadOnlyList<DueDeletion>> DueAsync(DateTimeOffset now) =>
            Task.FromResult<IReadOnlyList<DueDeletion>>([.. Accounts
                .Where(a => AccountDeletion.IsDue(a.Value.Due, now))
                .Select(a => new DueDeletion(a.Key, a.Value.Email, "de", a.Value.Administrator))]);

        public Task DeleteAsync(string accountId)
        {
            Calls.Add($"delete:{accountId}");
            if (Failing.Contains(accountId)) throw new InvalidOperationException("Datenbank: " + Accounts[accountId].Email);
            Accounts.Remove(accountId);
            return Task.CompletedTask;
        }

        public Task<DeletionReport> ReportAsync(DateTimeOffset now) => throw new NotSupportedException();
        public Task<DeletionRequest?> CurrentAsync(string accountId) => throw new NotSupportedException();
        public Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now) => throw new NotSupportedException();
        public Task<bool> CancelAsync(string accountId, Guid deletionId) => throw new NotSupportedException();
        public string CreateCancelToken(string accountId, DeletionRequest request) => throw new NotSupportedException();
        public Guid? ReadCancelToken(string accountId, string token) => throw new NotSupportedException();
    }

    private sealed class Pending(Store store) : IPendingMail
    {
        public Task<int> DiscardForAsync(string email)
        {
            store.Calls.Add($"discard:{email}");
            return Task.FromResult(0);
        }
    }

    private void Given(string id, TimeSpan dueIn, bool administrator = false)
    {
        _store.Accounts[id] = (Now + dueIn, $"{id}@example.test", administrator);
        _administration.Add(id, a => a.IsAdministrator = administrator);
    }

    private Task<DeletionRun> Run() =>
        ProcessDueDeletionsHandler.Handle(new(), _store, _administration, _pending, _outbox, new FixedTime());

    [Test]
    public async Task DueAccount_IsDeleted_AndTheFormerAddressIsTold()
    {
        Given("a", TimeSpan.FromMinutes(-1));

        var run = await Run();

        await Assert.That(run.Deleted).IsEquivalentTo(["a"]);
        await Assert.That(_store.Accounts).IsEmpty();
        var mail = _outbox.Sent.Single();
        await Assert.That(mail.Kind).IsEqualTo(AccountMailKind.AccountDeleted);
        await Assert.That(mail.To).IsEqualTo("a@example.test");
        await Assert.That(mail.LanguageCode).IsEqualTo("de");
        await Assert.That(mail.AccountId).IsNull();
    }

    [Test]
    public async Task PendingMessages_AreDiscarded_BeforeTheAccountIsDeleted()
    {
        Given("a", TimeSpan.FromMinutes(-1));

        await Run();

        await Assert.That(string.Join(" > ", _store.Calls)).IsEqualTo("discard:a@example.test > delete:a");
    }

    [Test]
    public async Task FailingDeletion_KeepsTheAccount_SendsNothing_AndIsRetried()
    {
        Given("a", TimeSpan.FromMinutes(-1));
        Given("b", TimeSpan.FromMinutes(-1));
        _store.Failing.Add("a");

        var first = await Run();

        await Assert.That(first.Deleted).IsEquivalentTo(["b"]); // ein Konto hält die übrigen nicht auf
        await Assert.That(first.Failed.Single().AccountId).IsEqualTo("a");
        await Assert.That(first.Failed.Single().Error).IsEqualTo(nameof(InvalidOperationException)); // nie der Text
        await Assert.That(_store.Accounts.ContainsKey("a")).IsTrue();
        await Assert.That(_outbox.Sent.Single().To).IsEqualTo("b@example.test");

        _store.Failing.Clear();
        var second = await Run();

        await Assert.That(second.Deleted).IsEquivalentTo(["a"]);
        await Assert.That(_store.Accounts).IsEmpty();
    }

    [Test]
    public async Task AccountNotYetDue_IsLeftAlone()
    {
        Given("a", TimeSpan.FromMinutes(1));

        var run = await Run();

        await Assert.That(run.Deleted).IsEmpty();
        await Assert.That(_store.Calls).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task LastAdministrator_IsKept_AndReported()
    {
        Given("a", TimeSpan.FromMinutes(-1), administrator: true);

        var run = await Run();

        await Assert.That(run.Deleted).IsEmpty();
        await Assert.That(run.BlockedByLastAdministrator).IsEquivalentTo(["a"]);
        await Assert.That(_store.Accounts.ContainsKey("a")).IsTrue();
        await Assert.That(_store.Calls).IsEmpty();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Administrator_IsDeleted_WhenAnotherActiveOneExists()
    {
        Given("a", TimeSpan.FromMinutes(-1), administrator: true);
        _administration.Add("b", x => x.IsAdministrator = true);

        var run = await Run();

        await Assert.That(run.Deleted).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task OtherAdministrator_InTheDeletionPeriod_DoesNotCount()
    {
        Given("a", TimeSpan.FromMinutes(-1), administrator: true);
        _administration.Add("b", x => { x.IsAdministrator = true; x.DeletionPending = true; });

        var run = await Run();

        await Assert.That(run.BlockedByLastAdministrator).IsEquivalentTo(["a"]);
    }
}
