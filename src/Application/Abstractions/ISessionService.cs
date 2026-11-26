using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record SessionInfo(SignInMethod Method, DateTimeOffset AuthenticatedAt);

public interface ISessionService
{
    Task StartAsync(string accountId, SignInMethod method);

    /// <summary>Nach Änderungen am Security Stamp: eigene Sitzung behalten, Methode und Zeit unverändert.</summary>
    Task RefreshAsync(string accountId);

    Task<SessionInfo?> CurrentAsync();

    /// <summary>
    /// Prüft die Sitzung der laufenden Anfrage sofort gegen die Datenbank, ohne auf das Prüfintervall zu warten.
    /// false, wenn sich seit ihrer Ausstellung der Security Stamp geändert hat oder das Konto gesperrt ist.
    /// </summary>
    Task<bool> IsStillValidAsync();

    Task EndAsync();

    /// <summary>"Passwort richtig, zweiter Faktor offen": 5 Minuten, gewährt keinen Zugriff.</summary>
    Task StartPendingSecondFactorAsync(string accountId);

    /// <summary>null, wenn abgelaufen oder seither der Security Stamp geändert wurde.</summary>
    Task<string?> PendingAccountIdAsync();

    Task EndPendingAsync();
}
