using System.Security.Cryptography;
using System.Text;
using App.Application.Abstractions;
using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Identity;

public sealed class UnknownSignInStore(AppDbContext database, IOptions<IdentityOptions> options, TimeProvider time)
    : IUnknownSignInStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public static Task<int> RemoveExpiredAsync(AppDbContext database, DateTimeOffset now, CancellationToken ct)
    {
        var limit = now - Retention;
        return database.UnknownSignIns.Where(u => u.LastAttemptAt < limit).ExecuteDeleteAsync(ct);
    }

    public async Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action)
    {
        var key = KeyOf(email);
        var now = time.GetUtcNow();
        await using var transaction = await database.Database.BeginTransactionAsync();
        // Legt die Zeile an oder sperrt die vorhandene; auch parallele Erstversuche warten hier aufeinander.
        await database.Database.ExecuteSqlAsync($"""
            INSERT INTO "UnknownSignIns" ("Key", "Failures", "LastAttemptAt") VALUES ({key}, 0, {now})
            ON CONFLICT ("Key") DO UPDATE SET "LastAttemptAt" = {now}
            """);
        var result = await action();
        await transaction.CommitAsync();
        return result;
    }

    public async Task<bool> IsLockedAsync(EmailAddress email)
    {
        var key = KeyOf(email);
        var row = await database.UnknownSignIns.AsNoTracking().SingleAsync(u => u.Key == key);
        return new FailureState(row.Failures, row.LockedUntil).IsLocked(time.GetUtcNow());
    }

    /// <remarks>Nur innerhalb von <see cref="ExclusiveAsync{T}"/> aufrufen.</remarks>
    public async Task RegisterFailureAsync(EmailAddress email)
    {
        var key = KeyOf(email);
        var row = await database.UnknownSignIns.SingleAsync(u => u.Key == key);
        var lockout = options.Value.Lockout;
        var next = new FailureState(row.Failures, row.LockedUntil)
            .AfterFailure(lockout.MaxFailedAccessAttempts, lockout.DefaultLockoutTimeSpan, time.GetUtcNow());
        (row.Failures, row.LockedUntil) = (next.Failures, next.LockedUntil);
        await database.SaveChangesAsync();
    }

    private static string KeyOf(EmailAddress email) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Value.ToUpperInvariant())));
}
