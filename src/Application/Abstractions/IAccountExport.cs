namespace App.Application.Abstractions;

public record ExportedAccount(string Email, string? DisplayName, string Language, string Theme, string ColorTheme,
    bool EmailConfirmed, IReadOnlyList<string> Roles, DateTimeOffset? BlockedAt, DateTimeOffset? LockedOutUntil,
    bool TwoFactorEnabled);

public record ExportedPasskey(string Name, DateTimeOffset CreatedAt);

/// <summary>Role: "target" (die Aktion galt dem Konto) oder "actor" (das Konto hat sie ausgeführt).</summary>
public record ExportedAdminEntry(string Action, DateTimeOffset At, string Role);

public record ExportedMessage(string Kind, DateTimeOffset At);

/// <summary>
/// Alles, was die Anwendung zu einem Konto speichert, außer Geheimnissen. Bewusst ohne Passwort-Hash, Schlüssel,
/// Wiederherstellungscodes, Passkey-Schlüssel und Kennungen: Der Aufbau schließt sie aus.
/// </summary>
public record AccountExportDocument(DateTimeOffset ExportedAt, ExportedAccount Account,
    IReadOnlyList<ExportedPasskey> Passkeys, IReadOnlyList<ExportedAdminEntry> AdminLog,
    IReadOnlyList<ExportedMessage> Messages);

public interface IAccountExport
{
    /// <summary>null, wenn es das Konto nicht gibt.</summary>
    Task<AccountExportDocument?> BuildAsync(string accountId, DateTimeOffset now);
}
