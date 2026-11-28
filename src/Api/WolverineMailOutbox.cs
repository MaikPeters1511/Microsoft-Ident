using App.Application.Abstractions;
using App.Application.Features.Mail;
using Wolverine;

namespace App.Api;

/// <remarks>
/// Scheitert das Speichern, wirft Wolverine nicht: Es versucht es mehrfach, verwirft dann die Nachricht und
/// protokolliert das. Die bereits wirksame Änderung bleibt damit erfolgreich.
/// </remarks>
public sealed class WolverineMailOutbox(IMessageBus bus, TimeProvider time) : IMailOutbox
{
    public Task QueueAsync(AccountMail mail) => bus.PublishAsync(
        mail.AcceptedAt == default ? mail with { AcceptedAt = time.GetUtcNow() } : mail).AsTask();

    // Nur im Arbeitsspeicher; gespeichert wird nach der Anfrage.
    public Task DeferAsync(AccountMail mail) =>
        bus.PublishAsync(new DeferredMail(mail with { AcceptedAt = time.GetUtcNow() })).AsTask();
}
