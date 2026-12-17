using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

/// <summary>
/// Liest nur per Projektion, nie die Entity: So gelangen Hash, Schlüssel, Codes und Stempel gar nicht erst in den
/// Speicher dieser Klasse.
/// </summary>
public sealed class AccountExport(AppDbContext database) : IAccountExport
{
    public async Task<AccountExportDocument?> BuildAsync(string accountId, DateTimeOffset now)
    {
        var administrator = AccountRoles.Administrator.ToUpperInvariant();
        var isAdministrator = (from membership in database.UserRoles
                               join role in database.Roles on membership.RoleId equals role.Id
                               where role.NormalizedName == administrator && membership.UserId == accountId
                               select membership.UserId).Any();
        var row = await database.Users.AsNoTracking().Where(u => u.Id == accountId)
            .Select(u => new
            {
                u.Email, u.DisplayName, u.Language, u.Theme, u.ColorTheme, u.EmailConfirmed, u.BlockedAt, u.LockoutEnd,
                u.TwoFactorEnabled, IsAdministrator = isAdministrator,
            })
            .SingleOrDefaultAsync();
        if (row is null) return null;

        var passkeys = await database.Set<IdentityUserPasskey<string>>().AsNoTracking()
            .Where(p => p.UserId == accountId).OrderBy(p => p.Data.CreatedAt)
            .Select(p => new { p.Data.Name, p.Data.CreatedAt }).ToListAsync();
        // Nur Aktion, Zeitpunkt und Rolle: Die Kennung des anderen Beteiligten gehört nicht in diesen Export.
        var log = await database.AdminAudit.AsNoTracking()
            .Where(e => e.TargetId == accountId || e.ActorId == accountId).OrderBy(e => e.Id)
            .Select(e => new { e.Action, e.At, IsTarget = e.TargetId == accountId }).ToListAsync();
        var messages = await database.MessageHistory.AsNoTracking()
            .Where(h => h.AccountId == accountId).OrderBy(h => h.At).ThenBy(h => h.Id)
            .Select(h => new { h.Kind, h.At }).ToListAsync();

        return new(now,
            new(row.Email!, row.DisplayName, row.Language, row.Theme.ToString(), row.ColorTheme.ToString(),
                row.EmailConfirmed, AccountRoles.For(row.IsAdministrator), row.BlockedAt,
                row.LockoutEnd > now ? row.LockoutEnd : null, row.TwoFactorEnabled),
            [.. passkeys.Select(p => new ExportedPasskey(p.Name ?? "", p.CreatedAt))],
            [.. log.Select(e => new ExportedAdminEntry(e.Action, e.At, e.IsTarget ? "target" : "actor"))],
            [.. messages.Select(m => new ExportedMessage(((AccountMailKind)m.Kind).ToString(), m.At))]);
    }
}
