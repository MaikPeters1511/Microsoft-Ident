using App.Domain.Accounts;

namespace App.Domain.Tests;

public class FailureStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    private static FailureState Fail(FailureState state, int times, DateTimeOffset at)
    {
        for (var i = 0; i < times; i++) state = state.AfterFailure(5, Lockout, at);
        return state;
    }

    [Test]
    public async Task FourFailures_DoNotLock()
    {
        var state = Fail(default, 4, Now);

        await Assert.That(state.Failures).IsEqualTo(4);
        await Assert.That(state.IsLocked(Now)).IsFalse();
    }

    // Wie UserManager.AccessFailedAsync: Mit dem Beginn der Sperre zählt es wieder von vorn.
    [Test]
    public async Task FifthFailure_LocksFor15Minutes_AndRestartsTheCount()
    {
        var state = Fail(default, 5, Now);

        await Assert.That(state).IsEqualTo(new FailureState(0, Now + Lockout));
        await Assert.That(state.IsLocked(Now + Lockout - TimeSpan.FromSeconds(1))).IsTrue();
        await Assert.That(state.IsLocked(Now + Lockout)).IsFalse();
    }

    [Test]
    public async Task AfterTheLockout_FiveNewFailuresAreNeeded()
    {
        var later = Now + Lockout;
        var state = Fail(Fail(default, 5, Now), 4, later);

        await Assert.That(state.IsLocked(later)).IsFalse();
        await Assert.That(Fail(state, 1, later).IsLocked(later)).IsTrue();
    }
}
