using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

/// <summary>Das Konto der Sicherung darf alles lesen und sonst nichts. Nach jedem Schemaschritt, für neue Tabellen.</summary>
public static class BackupRoleGrants
{
    public static async Task ApplyAsync(AppDbContext database, string role)
    {
        if (!ApiRoleGrants.IsValidName(role)) throw new InvalidOperationException("Database:BackupRole ist kein zulässiger Name.");
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            $"GRANT USAGE ON SCHEMA public TO {role}",
            $"GRANT SELECT ON ALL TABLES IN SCHEMA public TO {role}",
            $"GRANT SELECT ON ALL SEQUENCES IN SCHEMA public TO {role}",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
