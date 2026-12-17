namespace App.Infrastructure.Identity;

/// <summary>
/// Art und Zeitpunkt einer zugestellten Nachricht zu einem Konto. Nie Adresse, Text oder Link.
/// Kein Fremdschlüssel: Das Löschen geschieht ausdrücklich in der Transaktion der Kontolöschung.
/// </summary>
public sealed class MessageHistoryEntry
{
    public long Id { get; set; }
    public required string AccountId { get; init; }
    public int Kind { get; init; }
    public DateTimeOffset At { get; init; }
}
