using App.Application.Abstractions;
using App.Application.Features.Registration;
using Wolverine;

namespace App.Api;

// Lokale Warteschlange im Arbeitsspeicher. Scheitert die Verarbeitung, wird die Nachricht verworfen (DeliveryPolicy).
public sealed class WolverineRegistrationQueue(IMessageBus bus) : IRegistrationQueue
{
    public Task QueueAsync(CompleteRegistration registration) => bus.PublishAsync(registration).AsTask();
}
