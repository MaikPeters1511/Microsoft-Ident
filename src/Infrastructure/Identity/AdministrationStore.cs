using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class AdministrationStore(UserManager<ApplicationUser> users, AppDbContext database, TimeProvider time)
    : IAdministrationStore
{
    // Eine Sperre für alle Änderungen an Rollen und Sperren; sie endet mit der Transaktion.
    private const long AdministrationLock = 0x41444D494E;

    private IQueryable<string> AdministratorIds()
    {
        var name = AccountRoles.Administrator.ToUpperInvariant();
        return from membership in database.UserRoles
               join role in database.Roles on membership.RoleId equals role.Id
               where role.NormalizedName == name
               select membership.UserId;
    }

    public async Task<AccountPage> SearchAsync(string search, int page, int pageSize)
    {
        var query = database.Users.AsNoTracking();
        if (search.Length > 0)
        {
            // % und _ sind Suchtext, keine Platzhalter.
            var pattern = $"%{search.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
            query = query.Where(u => EF.Functions.ILike(u.Email!, pattern, @"\")
                || (u.DisplayName != null && EF.Functions.ILike(u.DisplayName, pattern, @"\")));
        }

        var total = await query.CountAsync();
        var administrators = AdministratorIds();
        var rows = await query.OrderBy(u => u.NormalizedEmail).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new
            {
                u.Id, u.Email, u.DisplayName, u.EmailConfirmed, u.TwoFactorEnabled, u.BlockedAt,
                IsAdministrator = administrators.Contains(u.Id),
            })
            .ToListAsync();
        return new([.. rows.Select(r => new AccountSummary(r.Id, r.Email!, r.DisplayName, r.EmailConfirmed,
            AccountRoles.For(r.IsAdministrator), r.TwoFactorEnabled, r.BlockedAt is not null))], page, pageSize, total);
    }

    public async Task<AccountDetails?> FindAsync(string accountId)
    {
        var administrators = AdministratorIds();
        // Projektion statt Entity: liest immer aus der Datenbank und lädt keine Geheimnisse.
        var row = await database.Users.AsNoTracking().Where(u => u.Id == accountId)
            .Select(u => new
            {
                u.Id, u.Email, u.DisplayName, u.EmailConfirmed, u.TwoFactorEnabled, u.BlockedAt, u.LockoutEnd,
                IsAdministrator = administrators.Contains(u.Id),
                Passkeys = database.Set<IdentityUserPasskey<string>>().Count(p => p.UserId == u.Id),
            })
            .SingleOrDefaultAsync();
        return row is null ? null : new(row.Id, row.Email!, row.DisplayName, row.EmailConfirmed,
            AccountRoles.For(row.IsAdministrator), row.TwoFactorEnabled, row.Passkeys, row.BlockedAt,
            row.LockoutEnd > time.GetUtcNow() ? row.LockoutEnd : null);
    }

    public Task<bool> IsActiveAdministratorAsync(string accountId)
    {
        var administrators = AdministratorIds();
        return database.Users.AsNoTracking().AnyAsync(u =>
            u.Id == accountId && u.EmailConfirmed && u.BlockedAt == null && u.DeletionDueAt == null
            && administrators.Contains(u.Id));
    }

    public Task<bool> HasAdministratorAsync() => AdministratorIds().AnyAsync();

    public Task<bool> OtherActiveAdministratorExistsAsync(string excludingAccountId)
    {
        var administrators = AdministratorIds();
        return database.Users.AsNoTracking().AnyAsync(u => u.Id != excludingAccountId && u.EmailConfirmed
            && u.BlockedAt == null && u.DeletionDueAt == null && administrators.Contains(u.Id));
    }

    public async Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action)
    {
        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdministrationLock})");
        if (targetId is not null)
        {
            // Dieselbe Zeilensperre wie bei Anmeldeversuchen.
            await database.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "AspNetUsers" WHERE "Id" = {targetId} FOR UPDATE""");
            if (await users.FindByIdAsync(targetId) is { } target)
                await database.Entry(target).ReloadAsync();
        }
        var result = await action();
        await transaction.CommitAsync();
        return result;
    }

    public async Task GrantAdministratorAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        Ensure(await users.AddToRoleAsync(user, AccountRoles.Administrator));
        // Beendet alle Sitzungen: Auch eine vor der Beförderung begonnene darf nicht weiterlaufen.
        Ensure(await users.UpdateSecurityStampAsync(user));
    }

    public async Task RevokeAdministratorAsync(string accountId) =>
        Ensure(await users.RemoveFromRoleAsync(await RequireAsync(accountId), AccountRoles.Administrator));

    public async Task BlockAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        user.BlockedAt = time.GetUtcNow();
        Ensure(await users.UpdateSecurityStampAsync(user)); // speichert auch BlockedAt
    }

    public async Task UnblockAsync(string accountId)
    {
        var user = await RequireAsync(accountId);
        user.BlockedAt = null;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        // Neuer Stamp: Was während der Sperre entstanden ist, gilt nicht wieder. Speichert auch die übrigen Felder.
        Ensure(await users.UpdateSecurityStampAsync(user));
    }

    public async Task RecordAsync(string? actorId, string targetId, AdminAction action)
    {
        database.AdminAudit.Add(new()
        {
            ActorId = actorId, TargetId = targetId, Action = action.ToString(), At = time.GetUtcNow(),
        });
        await database.SaveChangesAsync();
    }

    private async Task<ApplicationUser> RequireAsync(string accountId) =>
        await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Administrative Änderung fehlgeschlagen: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }
}
