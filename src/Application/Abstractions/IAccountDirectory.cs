using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record NewAccount(EmailAddress Email, string Password, Language Language, Theme Theme, ColorTheme ColorTheme);

public record AccountRef(string Id, string Email, Language Language, bool Confirmed, bool TwoFactorEnabled = false,
    bool Blocked = false, string Stamp = "", DateTimeOffset? DeletionDueAt = null)
{
    /// <summary>In der Löschfrist: nicht anmeldbar, ohne dass das von außen erkennbar ist.</summary>
    public bool DeletionPending => DeletionDueAt is not null;
}

public interface IAccountDirectory
{
    /// <summary>Liefert Fehlercodes; leer bedeutet gültig.</summary>
    Task<IReadOnlyList<string>> ValidatePasswordAsync(string password);

    Task<AccountRef?> FindByEmailAsync(EmailAddress email);

    /// <summary>null, wenn die Adresse inzwischen vergeben ist.</summary>
    Task<AccountRef?> TryCreateAsync(NewAccount account);

    Task<AccountRef?> FindByIdAsync(string accountId);

    /// <summary>Prüft den Bestätigungslink, ohne ihn zu verbrauchen.</summary>
    Task<bool> VerifyConfirmationTokenAsync(AccountRef account, string token);

    /// <summary>URL-sicheres Token.</summary>
    Task<string> CreateConfirmationTokenAsync(AccountRef account);

    Task<bool> ConfirmAsync(string accountId, string token);

    /// <summary>Gleicht die Antwortzeit an den Fall "neues Konto" an.</summary>
    void SpendPasswordHashTime(string password);
}
