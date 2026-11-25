namespace App.Application.Abstractions;

public record AuthenticatorSetup(string SharedKey, string Uri);

public record TwoFactorStatus(bool Enabled, int RecoveryCodesLeft);

public interface ISecondFactorService
{
    Task<TwoFactorStatus> StatusAsync(string accountId);

    /// <summary>Erzeugt einen neuen Schlüssel.</summary>
    Task<AuthenticatorSetup> BeginSetupAsync(string accountId);

    /// <summary>Jeder Code gilt nur einmal. Nur innerhalb von ExclusiveAsync aufrufen.</summary>
    Task<bool> VerifyAuthenticatorCodeAsync(string accountId, string code);

    /// <summary>Nur innerhalb von ExclusiveAsync aufrufen.</summary>
    Task<bool> RedeemRecoveryCodeAsync(string accountId, string code);

    Task<IReadOnlyList<string>> EnableAsync(string accountId);

    /// <summary>Entfernt Schlüssel und Wiederherstellungscodes.</summary>
    Task DisableAsync(string accountId);

    Task<IReadOnlyList<string>> RegenerateRecoveryCodesAsync(string accountId);
}
