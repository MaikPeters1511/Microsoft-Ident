using App.Application.Features.Mail;

namespace App.Application.Abstractions;

public interface IMailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

/// <summary>Stellt Nachrichten zum asynchronen Versand ein.</summary>
public interface IMailOutbox
{
    Task QueueAsync(AccountMail mail);
}
