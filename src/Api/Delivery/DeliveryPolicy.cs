using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Infrastructure.Delivery;
using JasperFx;
using JasperFx.CodeGeneration;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Runtime.Handlers;

namespace App.Api.Delivery;

/// <summary>
/// Wolverine speichert gescheiterte Nachrichten, auch nicht dauerhafte, mit ihrem Inhalt. Deshalb wird alles außer
/// der Mail nach einem Fehler verworfen; das gilt auch für künftige Nachrichten. Direkte Aufrufe werfen weiterhin.
/// </summary>
public sealed class DeliveryPolicy(TimeSpan[] retryDelays) : IHandlerPolicy
{
    public void Apply(IReadOnlyList<HandlerChain> chains, GenerationRules rules, IServiceContainer container)
    {
        foreach (var chain in chains)
        {
            if (chain.MessageType == typeof(CompleteRegistration))
            {
                chain.OnAnyException().Discard().And((runtime, _, error) =>
                {
                    runtime.Services.GetRequiredService<RegistrationFailures>().Add(error);
                    return ValueTask.CompletedTask;
                });
                continue;
            }
            if (chain.MessageType != typeof(AccountMail))
            {
                chain.OnAnyException().Discard();
                continue;
            }
            // Reihenfolge: Die erste passende Regel gilt.
            chain.OnException<DeliveryFailedException>().MoveToErrorQueue();
            chain.OnAnyException().ScheduleRetryIndefinitely(retryDelays);
        }
    }
}
