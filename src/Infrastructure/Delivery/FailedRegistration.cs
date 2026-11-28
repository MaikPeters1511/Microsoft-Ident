namespace App.Infrastructure.Delivery;

/// <summary>Bewusst nur Zeitpunkt und Art: keine Adresse, kein Passwort, kein Fehlertext.</summary>
public sealed class FailedRegistration
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Error { get; set; }
}
