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

    /// <summary>
    /// Wie QueueAsync, aber erst nach der laufenden Anfrage gespeichert. Für Wege, deren Dauer nicht verraten darf,
    /// ob es ein Konto gibt.
    /// </summary>
    Task DeferAsync(AccountMail mail);
}
