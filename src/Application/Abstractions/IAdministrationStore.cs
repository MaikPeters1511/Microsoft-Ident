using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record AccountSummary(string Id, string Email, string? DisplayName, bool Confirmed,
    IReadOnlyList<string> Roles, bool TwoFactorEnabled, bool Blocked);

/// <summary>Bewusst ohne Hashes, Schlüssel, Codes oder Credential-Daten.</summary>
public record AccountDetails(string Id, string Email, string? DisplayName, bool Confirmed,
    IReadOnlyList<string> Roles, bool TwoFactorEnabled, int PasskeyCount,
    DateTimeOffset? BlockedAt, DateTimeOffset? LockedOutUntil);

public record AccountPage(IReadOnlyList<AccountSummary> Items, int Page, int PageSize, int Total);

public interface IAdministrationStore
{
    Task<AccountPage> SearchAsync(string search, int page, int pageSize);

    /// <summary>LockedOutUntil ist nur gesetzt, solange die automatische Sperre läuft.</summary>
    Task<AccountDetails?> FindAsync(string accountId);

    /// <summary>Administrator, bestätigt und nicht gesperrt.</summary>
    Task<bool> IsActiveAdministratorAsync(string accountId);

    Task<bool> HasAdministratorAsync();

    /// <summary>Gibt es einen anderen Administrator, bestätigt, nicht gesperrt und nicht in der Löschfrist?</summary>
    Task<bool> OtherActiveAdministratorExistsAsync(string excludingAccountId);

    /// <summary>
    /// Führt eine Änderung an Rollen oder Sperren exklusiv aus, in einer Transaktion und über alle Instanzen hinweg.
    /// Ist ein Zielkonto angegeben, wird es zusätzlich gegen Anmeldeversuche gesperrt und neu geladen.
    /// </summary>
    Task<T> ExclusiveAsync<T>(string? targetId, Func<Task<T>> action);

    /// <summary>Vergibt die Rolle und beendet alle Sitzungen des Kontos.</summary>
    Task GrantAdministratorAsync(string accountId);

    Task RevokeAdministratorAsync(string accountId);

    /// <summary>Setzt die administrative Sperre und beendet Sitzungen.</summary>
    Task BlockAsync(string accountId);

    /// <summary>Hebt administrative und automatische Sperre auf.</summary>
    Task UnblockAsync(string accountId);

    /// <summary>actorId null: durch die Anwendung selbst. Gehört in dieselbe Transaktion wie die Änderung.</summary>
    Task RecordAsync(string? actorId, string targetId, AdminAction action);
}
