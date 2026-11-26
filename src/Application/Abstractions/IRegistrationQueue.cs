using App.Application.Features.Registration;

namespace App.Application.Abstractions;

/// <summary>Stellt geprüfte Registrierungen zur Verarbeitung nach der Antwort ein.</summary>
public interface IRegistrationQueue
{
    Task QueueAsync(CompleteRegistration registration);
}
