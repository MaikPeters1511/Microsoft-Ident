namespace App.Application.Features.Delivery;

/// <summary>Bewusst nur Art und Zeitpunkt: Die Ausgabe darf keine Adressen oder Kennungen enthalten.</summary>
public record DeliveryItem(string Kind, DateTimeOffset Since);

public record DeliverySnapshot(IReadOnlyList<DeliveryItem> OpenMails, IReadOnlyList<DeliveryItem> FailedMails,
    IReadOnlyList<DeliveryItem> FailedRegistrations);

public static class DeliveryReport
{
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    public static (bool Healthy, IReadOnlyList<string> Lines) Evaluate(DeliverySnapshot snapshot, DateTimeOffset now)
    {
        var lines = new List<string>();
        void Add(string title, IEnumerable<DeliveryItem> items) => lines.AddRange(items.GroupBy(i => i.Kind)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{title}, {g.Key}: {g.Count()}, älteste {(int)(now - g.Min(i => i.Since)).TotalMinutes} min"));

        Add("Gescheiterte Nachrichten", snapshot.FailedMails);
        Add("Festhängende Nachrichten", snapshot.OpenMails.Where(m => now - m.Since > StuckAfter));
        Add("Gescheiterte Registrierungen", snapshot.FailedRegistrations);
        var healthy = lines.Count == 0;
        if (healthy) lines.Add($"Zustellung in Ordnung. Offene Nachrichten: {snapshot.OpenMails.Count}.");
        return (healthy, lines);
    }
}
