using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public enum RestorePhase { None, Incomplete, ResetPending }

/// <summary>Die Markierung, die deploy/backup/restore.sh in der Datenbank hinterlässt.</summary>
public static class RestoreState
{
    public static Task<bool> IsPendingAsync(AppDbContext database, CancellationToken cancellationToken = default) =>
        database.Database.SqlQueryRaw<bool>("SELECT to_regclass('public.app_restore') IS NOT NULL AS \"Value\"")
            .SingleAsync(cancellationToken);

    public static async Task<RestorePhase> ReadAsync(AppDbContext database)
    {
        if (!await IsPendingAsync(database)) return RestorePhase.None;
        var states = await database.Database.SqlQueryRaw<string>("SELECT state AS \"Value\" FROM app_restore").ToListAsync();
        // Alles Unerwartete gilt als unvollständig.
        return states is ["reset-pending"] ? RestorePhase.ResetPending : RestorePhase.Incomplete;
    }

    /// <summary>
    /// Länger als das größte erlaubte Prüfintervall der Sitzungen (1 Minute). Jüngere Cookies prüft Identity nicht
    /// gegen den Security Stamp. Bewusst nicht einstellbar.
    /// </summary>
    public static readonly TimeSpan SessionCheckDelay = TimeSpan.FromSeconds(61);

    /// <summary>
    /// Der wiederhergestellte Stand ist alt: Sitzungen, gemerkte Geräte und Links verfallen (neuer Security Stamp),
    /// gespeicherte Nachrichten werden nicht erneut versendet. In einer Transaktion mit dem Entfernen der Markierung.
    /// </summary>
    public static async Task CompleteAsync(AppDbContext database)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            "UPDATE \"AspNetUsers\" SET \"SecurityStamp\" = upper(replace(gen_random_uuid()::text, '-', ''))",
            "DELETE FROM wolverine_incoming_envelopes",
            "DELETE FROM wolverine_outgoing_envelopes",
            "DELETE FROM wolverine_dead_letters",
            "DELETE FROM wolverine_control_queue",
            "DELETE FROM \"FailedRegistrations\"",
            "DROP TABLE app_restore",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
