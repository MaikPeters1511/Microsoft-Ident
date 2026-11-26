using App.Domain.Accounts;

namespace App.Application.Abstractions;

public record SessionInfo(SignInMethod Method, DateTimeOffset AuthenticatedAt);

/// <summary>Geprüfte Anmeldedaten: Konto und der Security Stamp, für den die Prüfung galt.</summary>
public record VerifiedSignIn(string AccountId, string Stamp);

public record PendingSignIn(string AccountId, string Stamp);

public interface ISessionService
{
    /// <summary>
    /// Beginnt die Sitzung nur, wenn für das Konto noch der geprüfte Stand gilt. false: seither wurde etwas
    /// geändert, das Sitzungen beendet (etwa Passwort-Reset oder Sperre).
    /// </summary>
    Task<bool> StartAsync(string accountId, SignInMethod method, string stamp);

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
    Task StartPendingSecondFactorAsync(string accountId, string stamp);

    /// <summary>null, wenn abgelaufen oder seither der Security Stamp geändert wurde.</summary>
    Task<PendingSignIn?> PendingAsync();

    Task EndPendingAsync();
}
