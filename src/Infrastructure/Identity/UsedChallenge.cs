namespace App.Infrastructure.Identity;

/// <summary>Ein bereits eingelöster Passkey-Vorgang.</summary>
public sealed class UsedChallenge
{
    public required string Hash { get; init; }
    public DateTimeOffset UsedAt { get; init; }
}
