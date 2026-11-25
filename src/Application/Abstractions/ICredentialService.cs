namespace App.Application.Abstractions;

public enum PasswordResetStatus { Succeeded, InvalidLink, InvalidPassword }

/// <summary>Account nur bei Succeeded, Errors nur bei InvalidPassword.</summary>
public record PasswordResetOutcome(PasswordResetStatus Status, AccountRef? Account, IReadOnlyList<string> Errors);

public interface ICredentialService
{
    /// <summary>
    /// Führt die Aktion exklusiv für dieses Konto aus, auch über parallele Anfragen und Instanzen hinweg.
    /// Sperrprüfung, Passwortprüfung und Zählung gehören zusammen hinein.
    /// </summary>
    Task<T> ExclusiveAsync<T>(AccountRef account, Func<Task<T>> action);

    Task<bool> IsLockedAsync(AccountRef account);

    Task<bool> CheckPasswordAsync(AccountRef account, string password);

    /// <summary>Zählt einen Fehlversuch. true, wenn dadurch die Sperre begonnen hat.</summary>
    Task<bool> RegisterFailureAsync(AccountRef account);

    Task ResetFailuresAsync(AccountRef account);

    /// <summary>URL-sicheres Token.</summary>
    Task<string> CreatePasswordResetTokenAsync(AccountRef account);

    Task<PasswordResetOutcome> ResetPasswordAsync(string accountId, string token, string newPassword);
}
