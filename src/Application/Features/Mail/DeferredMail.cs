using App.Application.Abstractions;

namespace App.Application.Features.Mail;

public record DeferredMail(AccountMail Mail)
{
    public override string ToString() => nameof(DeferredMail); // keine Inhalte in Logs
}

public static class DeferredMailHandler
{
    public static Task Handle(DeferredMail deferred, IMailOutbox outbox) => outbox.QueueAsync(deferred.Mail);
}
