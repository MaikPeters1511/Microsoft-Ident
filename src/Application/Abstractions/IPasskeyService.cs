using App.Domain.Accounts;

namespace App.Application.Abstractions;

/// <summary>Id ist die Base64Url-kodierte Credential-ID.</summary>
public record PasskeyInfo(string Id, string Name, DateTimeOffset CreatedAt);

/// <summary>Geprüfte, noch nicht gespeicherte Registrierung; Inhalt nur für die Infrastructure.</summary>
public record VerifiedPasskey(object Handle);

public interface IPasskeyService
{
    Task<string> CreationOptionsAsync(string accountId);

    /// <summary>null: ungültig, schon verwendet, abgelaufen oder für ein anderes Konto.</summary>
    Task<VerifiedPasskey?> VerifyRegistrationAsync(string accountId, string credentialJson);

    Task AddAsync(string accountId, VerifiedPasskey passkey, PasskeyName name);

    Task<string> RequestOptionsAsync();

    /// <summary>
    /// Konto und geprüfter Stand bei gültiger, erstmals verwendeter Antwort; speichert den Signaturzähler.
    /// </summary>
    Task<VerifiedSignIn?> VerifyAssertionAsync(string credentialJson);

    Task<IReadOnlyList<PasskeyInfo>> ListAsync(string accountId);

    /// <summary>false, wenn es diesen Passkey in diesem Konto nicht gibt.</summary>
    Task<bool> RenameAsync(string accountId, string passkeyId, PasskeyName name);

    Task<bool> RemoveAsync(string accountId, string passkeyId);
}
