using App.Application.Features.Mail;

namespace App.Application.Tests;

public class MailQuotaTests
{
    private const AccountMailKind Reset = AccountMailKind.PasswordReset;
    private const string To = "a@example.test";
    private readonly Clock _clock = new();
    private readonly MailQuota _quota;

    public MailQuotaTests() => _quota = new(_clock);

    private int Take(int times, AccountMailKind kind = Reset, string to = To) =>
        Enumerable.Range(0, times).Count(_ => _quota.TryTake(kind, to));

    [Test]
    public async Task ThreeMailsOfAKind_ToOneRecipient_AreAllowed() =>
        await Assert.That(Take(5)).IsEqualTo(3);

    [Test]
    public async Task OtherKindsAndRecipients_AreIndependent()
    {
        Take(3);

        await Assert.That(Take(1, AccountMailKind.Confirmation)).IsEqualTo(1);
        await Assert.That(Take(1, to: "b@example.test")).IsEqualTo(1);
        await Assert.That(Take(1, to: "A@Example.Test")).IsEqualTo(0);
    }

    [Test]
    public async Task Quota_FreesAgain_FifteenMinutesAfterEachMail()
    {
        Take(1);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Take(2);

        _clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        await Assert.That(Take(1)).IsEqualTo(0);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(Take(2)).IsEqualTo(1);
    }

    [Test]
    public async Task ParallelRequests_CannotExceedTheQuota()
    {
        for (var round = 0; round < 2000; round++)
        {
            var allowed = 0;
            Parallel.For(0, 20, new ParallelOptions { MaxDegreeOfParallelism = 20 }, _ =>
            {
                if (_quota.TryTake(Reset, $"{round}@example.test")) Interlocked.Increment(ref allowed);
            });
            await Assert.That(allowed).IsEqualTo(3);
        }
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
