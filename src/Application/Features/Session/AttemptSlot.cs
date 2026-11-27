namespace App.Application.Features.Session;

/// <summary>
/// Mindestdauer jeder Prüfung eines Passworts oder Codes unter der Sperre, gelungen oder nicht. Gleichzeitige
/// Versuche laufen dort nacheinander; ohne feste Dauer verriete die Zeit, ob es ein Konto gibt oder ob das
/// Passwort richtig war. Wirkt nur, solange die Arbeit kürzer ist als das Fenster.
/// </summary>
public sealed class AttemptSlot(TimeSpan duration, TimeProvider time)
{
    public TimeSpan Duration => duration;

    public long Start() => time.GetTimestamp();

    /// <summary>Wartet den Rest des Fensters ab.</summary>
    public Task FillAsync(long startedAt)
    {
        var rest = duration - time.GetElapsedTime(startedAt);
        return rest > TimeSpan.Zero ? Task.Delay(rest, time) : Task.CompletedTask;
    }
}
