namespace App.Domain.Accounts;

/// <summary>Zählstand fehlgeschlagener Versuche, mit derselben Regel wie bei Konten.</summary>
public readonly record struct FailureState(int Failures, DateTimeOffset? LockedUntil)
{
    public bool IsLocked(DateTimeOffset now) => LockedUntil > now;

    public FailureState AfterFailure(int maximum, TimeSpan lockout, DateTimeOffset now) =>
        Failures + 1 >= maximum ? new(0, now + lockout) : this with { Failures = Failures + 1 };
}
