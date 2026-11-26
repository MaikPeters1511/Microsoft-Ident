namespace App.Application.Features.Mail;

/// <summary>
/// Begrenzt durch anonyme Anfragen ausgelöste Nachrichten, damit niemand ein fremdes Postfach fluten kann.
/// Gilt je Instanz. Gezählt wird nur für vorhandene Konten; damit ist auch der Speicherbedarf begrenzt.
/// </summary>
public sealed class MailQuota(TimeProvider time)
{
    private const int Limit = 3;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private readonly Dictionary<(AccountMailKind, string), Queue<DateTimeOffset>> _sent = [];
    private readonly Lock _gate = new();

    public bool TryTake(AccountMailKind kind, string to)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            var key = (kind, to.ToUpperInvariant());
            if (!_sent.TryGetValue(key, out var times)) _sent[key] = times = new();
            while (times.TryPeek(out var first) && now - first >= Window) times.Dequeue();
            if (times.Count >= Limit) return false;
            times.Enqueue(now);
            return true;
        }
    }
}
