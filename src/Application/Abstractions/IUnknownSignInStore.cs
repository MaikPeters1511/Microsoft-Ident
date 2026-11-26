using App.Domain.Accounts;

namespace App.Application.Abstractions;

/// <summary>Zählt Fehlversuche für Adressen ohne Konto. Gespeichert wird nie die Adresse im Klartext.</summary>
public interface IUnknownSignInStore
{
    /// <summary>Wie <see cref="ICredentialService.ExclusiveAsync{T}"/>, für eine Adresse ohne Konto.</summary>
    Task<T> ExclusiveAsync<T>(EmailAddress email, Func<Task<T>> action);

    Task<bool> IsLockedAsync(EmailAddress email);

    Task RegisterFailureAsync(EmailAddress email);
}
