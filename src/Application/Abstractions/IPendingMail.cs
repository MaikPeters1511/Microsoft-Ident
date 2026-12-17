namespace App.Application.Abstractions;

/// <summary>Noch nicht zugestellte Nachrichten, die bis zur Zustellung gespeichert liegen.</summary>
public interface IPendingMail
{
    /// <summary>Entfernt alle noch nicht zugestellten Nachrichten an die Adresse (auch gescheiterte). Liefert die Anzahl.</summary>
    Task<int> DiscardForAsync(string email);
}
