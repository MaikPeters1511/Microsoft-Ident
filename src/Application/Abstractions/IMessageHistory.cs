using App.Application.Features.Mail;

namespace App.Application.Abstractions;

/// <summary>
/// Art und Zeitpunkt zugestellter Nachrichten je Konto, für den Datenexport. Bewusst ohne Adresse, Text und Link:
/// Die Parameter geben das vor.
/// </summary>
public interface IMessageHistory
{
    Task RecordAsync(string accountId, AccountMailKind kind, DateTimeOffset at);
}
