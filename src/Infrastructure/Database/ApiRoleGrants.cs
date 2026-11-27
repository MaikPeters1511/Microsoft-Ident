using System.Text.RegularExpressions;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public static partial class ApiRoleGrants
{
    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex Name();

    public static bool IsValidName(string? role) => role is not null && Name().IsMatch(role);

    /// <summary>
    /// Nach jedem Schemaschritt, damit neue Tabellen erfasst sind. In einer Transaktion: Die laufende API darf das
    /// Admin-Protokoll nie auch nur kurz ändern können. Bewusst ohne Standardrechte für künftige Tabellen.
    /// </summary>
    public static async Task ApplyAsync(AppDbContext database, string role)
    {
        // Bezeichner lassen sich nicht als Parameter übergeben; deshalb die strenge Namensregel.
        if (!IsValidName(role)) throw new InvalidOperationException("Database:ApiRole ist kein zulässiger Name.");
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            $"GRANT USAGE ON SCHEMA public TO {role}",
            $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}",
            $"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {role}",
            $"REVOKE UPDATE, DELETE ON \"AdminAudit\" FROM {role}",
            $"REVOKE ALL ON \"__EFMigrationsHistory\" FROM {role}",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
