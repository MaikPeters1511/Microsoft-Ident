namespace App.Application.Abstractions;

public interface ISessionRevocation
{
    /// <summary>
    /// Beendet alle Sitzungen des Kontos, offene zweite Faktoren und früher versendete Links. Anmeldeverfahren
    /// bleiben unverändert.
    /// </summary>
    Task RevokeAsync(string accountId);
}
