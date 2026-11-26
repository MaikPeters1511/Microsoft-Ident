namespace App.Infrastructure.Identity;

/// <summary>Zählstand für eine Adresse ohne Konto. Key ist der Hash der Adresse, nie die Adresse selbst.</summary>
public sealed class UnknownSignIn
{
    public required string Key { get; init; }
    public int Failures { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset LastAttemptAt { get; init; }
}
