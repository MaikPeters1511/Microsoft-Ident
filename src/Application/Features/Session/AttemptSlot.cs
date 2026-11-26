namespace App.Application.Features.Session;

/// <summary>
/// Mindestdauer eines gezählten Fehlversuchs unter der Sperre. Gleichzeitige Versuche laufen dort nacheinander;
/// ohne feste Dauer verrieten schon wenige Millisekunden Unterschied je Versuch, ob es ein Konto gibt.
/// Wirkt nur, solange die Arbeit kürzer ist als das Fenster.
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
