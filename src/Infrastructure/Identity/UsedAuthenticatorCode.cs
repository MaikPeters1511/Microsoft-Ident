namespace App.Infrastructure.Identity;

/// <summary>Ein bereits benutzter App-Code eines Kontos, gespeichert als Hash.</summary>
public sealed class UsedAuthenticatorCode
{
    public required string AccountId { get; init; }
    public required string Hash { get; init; }
    public DateTimeOffset UsedAt { get; init; }
}
