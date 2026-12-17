namespace App.Application.Abstractions;

/// <summary>Eine vorgemerkte Löschung: Kennung (für den Widerruf), Zeitpunkt des Antrags und der Löschung.</summary>
public record DeletionRequest(Guid Id, DateTimeOffset RequestedAt, DateTimeOffset DueAt);

/// <summary>Eine fällige Löschung. IsAdministrator: besitzt die Rolle, unabhängig davon, ob sie noch aktiv wäre.</summary>
public record DueDeletion(string AccountId, string Email, string LanguageCode, bool IsAdministrator);

/// <summary>Pending: Konten in der Löschfrist. Overdue: Wie lange die überfälligen schon fällig sind.</summary>
public record DeletionReport(int Pending, IReadOnlyList<TimeSpan> Overdue);

public interface IAccountDeletionStore
{
    /// <summary>null, wenn für das Konto keine Löschung vorgemerkt ist.</summary>
    Task<DeletionRequest?> CurrentAsync(string accountId);

    /// <summary>
    /// Merkt die Löschung vor und beendet alle Sitzungen (neuer Security Stamp). Gehört in die Transaktion von
    /// <see cref="IAdministrationStore.ExclusiveAsync{T}"/>.
    /// </summary>
    Task<DeletionRequest> BeginAsync(string accountId, DateTimeOffset now);

    /// <summary>Hebt die Löschung auf, aber nur für genau diese Kennung. false, wenn sie nicht mehr gilt.</summary>
    Task<bool> CancelAsync(string accountId, Guid deletionId);

    /// <summary>URL-sicheres Token für den Widerruf; gültig bis zur Fälligkeit. Wird nicht gespeichert.</summary>
    string CreateCancelToken(string accountId, DeletionRequest request);

    /// <summary>Die Kennung der Löschung aus dem Token, wenn es echt, unverändert, nicht abgelaufen und für dieses Konto ist.</summary>
    Guid? ReadCancelToken(string accountId, string token);

    Task<IReadOnlyList<DueDeletion>> DueAsync(DateTimeOffset now);

    /// <summary>
    /// Entfernt das Konto mit allem, was zu ihm gehört, in der laufenden Transaktion; das Admin-Protokoll bleibt.
    /// Gehört in <see cref="IAdministrationStore.ExclusiveAsync{T}"/>.
    /// </summary>
    Task DeleteAsync(string accountId);

    Task<DeletionReport> ReportAsync(DateTimeOffset now);
}
