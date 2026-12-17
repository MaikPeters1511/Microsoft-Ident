using System.Security.Cryptography;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class AccountDeletionStore(UserManager<ApplicationUser> users, AppDbContext database,
    IDataProtectionProvider protection) : IAccountDeletionStore
{
    // Zeitlich begrenztes Token statt gespeichertem Wert: Es hängt nicht am Security Stamp (ein zurückgesetztes
    // Passwort entwertete es sonst) und braucht keine Ablage, die ein Geheimnis halten müsste.
    private ITimeLimitedDataProtector Protector =>
        protection.CreateProtector("App.AccountDeletion.Cancel").ToTimeLimitedDataProtector();

    public async Task<DeletionRequest?> CurrentAsync(string accountId) =>
        await database.Users.AsNoTracking().Where(u => u.Id == accountId && u.DeletionDueAt != null)
            .Select(u => new DeletionRequest(u.DeletionId!.Value, u.DeletionRequestedAt!.Value, u.DeletionDueAt!.Value))
            .SingleOrDefaultAsync();

    public async Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now)
    {
        var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
        var request = new DeletionRequest(Guid.NewGuid(), now, AccountDeletion.DueAt(now));
        (user.DeletionId, user.DeletionRequestedAt, user.DeletionDueAt) = (request.Id, request.RequestedAt, request.DueAt);
        // Neuer Stamp: beendet alle Sitzungen und offenen zweiten Faktoren und speichert die Spalten mit.
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException("Löschfrist konnte nicht gespeichert werden.");
        return request;
    }

    public async Task<bool> CancelAsync(string accountId, Guid deletionId)
    {
        // Eine Anweisung, bedingt auf die Kennung: Ein zweiter, gleichzeitiger Widerruf findet nichts mehr vor.
        var changed = await database.Users.Where(u => u.Id == accountId && u.DeletionId == deletionId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletionId, (Guid?)null)
                .SetProperty(u => u.DeletionRequestedAt, (DateTimeOffset?)null)
                .SetProperty(u => u.DeletionDueAt, (DateTimeOffset?)null));
        database.ChangeTracker.Clear(); // Ein schon geladenes Konto zeigte sonst noch die Löschfrist.
        return changed == 1;
    }

    public async Task<IReadOnlyList<DueDeletion>> DueAsync(DateTimeOffset now)
    {
        var role = AccountRoles.Administrator.ToUpperInvariant();
        var administrators = from membership in database.UserRoles
                             join r in database.Roles on membership.RoleId equals r.Id
                             where r.NormalizedName == role
                             select membership.UserId;
        var rows = await database.Users.AsNoTracking().Where(u => u.DeletionDueAt != null && u.DeletionDueAt <= now)
            .OrderBy(u => u.DeletionDueAt)
            .Select(u => new { u.Id, u.Email, u.Language, IsAdministrator = administrators.Contains(u.Id) })
            .ToListAsync();
        return [.. rows.Select(r => new DueDeletion(r.Id, r.Email!, r.Language, r.IsAdministrator))];
    }

    public async Task DeleteAsync(string accountId)
    {
        // Ohne Fremdschlüssel angelegt: Das gehört ausdrücklich in dieselbe Transaktion wie das Konto.
        await database.MessageHistory.Where(h => h.AccountId == accountId).ExecuteDeleteAsync();
        await database.UsedAuthenticatorCodes.Where(c => c.AccountId == accountId).ExecuteDeleteAsync();
        var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
        // Rollen, Passkeys, Tokens, Logins und Ansprüche fallen über ihre Fremdschlüssel mit. AdminAudit hat keinen:
        // Das Protokoll bleibt, und die API darf es ohnehin nicht ändern.
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException("Konto konnte nicht gelöscht werden.");
    }

    public async Task<DeletionReport> ReportAsync(DateTimeOffset now)
    {
        var dueDates = await database.Users.AsNoTracking().Where(u => u.DeletionDueAt != null)
            .Select(u => u.DeletionDueAt!.Value).ToListAsync();
        return new(dueDates.Count,
            [.. dueDates.Where(d => AccountDeletion.IsOverdue(d, now)).Select(d => now - d).Order()]);
    }

    public string CreateCancelToken(string accountId, DeletionRequest request) =>
        UrlToken.Encode(Protector.Protect($"{accountId}|{request.Id:N}", request.DueAt));

    public Guid? ReadCancelToken(string accountId, string token)
    {
        if (!UrlToken.TryDecode(token, out var decoded)) return null;
        try
        {
            return Protector.Unprotect(decoded).Split('|') is [var account, var id] && account == accountId
                && Guid.TryParseExact(id, "N", out var parsed) ? parsed : null;
        }
        catch (CryptographicException)
        {
            return null; // verändert, fremd oder abgelaufen
        }
    }
}
