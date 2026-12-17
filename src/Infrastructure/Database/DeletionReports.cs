using App.Application.Abstractions;
using App.Domain.Accounts;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

/// <summary>Auch für den Befehl des Betriebs, der ohne Identity und Schlüsselring auskommt.</summary>
public static class DeletionReports
{
    public static async Task<DeletionReport> BuildAsync(AppDbContext database, DateTimeOffset now)
    {
        var dueDates = await database.Users.AsNoTracking().Where(u => u.DeletionDueAt != null)
            .Select(u => u.DeletionDueAt!.Value).ToListAsync();
        return new(dueDates.Count,
            [.. dueDates.Where(d => AccountDeletion.IsOverdue(d, now)).Select(d => now - d).Order()]);
    }
}
