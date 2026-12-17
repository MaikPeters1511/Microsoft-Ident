namespace App.Domain.Accounts;

public enum DeletionRequestDecision { Apply, AlreadyRequested, LastAdministrator }

/// <summary>Löschfrist eines Kontos. Die Frist ist bewusst nicht konfigurierbar.</summary>
public static class AccountDeletion
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(14);
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(1);

    public static DateTimeOffset DueAt(DateTimeOffset requestedAt) => requestedAt + Period;

    public static bool IsDue(DateTimeOffset dueAt, DateTimeOffset now) => now >= dueAt;

    public static bool IsOverdue(DateTimeOffset dueAt, DateTimeOffset now) => now - dueAt > OverdueAfter;

    public static DeletionRequestDecision Decide(bool alreadyRequested, bool isActiveAdministrator,
        bool otherActiveAdministrator) =>
        alreadyRequested ? DeletionRequestDecision.AlreadyRequested
        : BlocksDeletion(isActiveAdministrator, otherActiveAdministrator) ? DeletionRequestDecision.LastAdministrator
        : DeletionRequestDecision.Apply;

    /// <summary>Ohne anderen aktiven Administrator darf ein Administrator nicht verschwinden.</summary>
    public static bool BlocksDeletion(bool isAdministrator, bool otherActiveAdministrator) =>
        isAdministrator && !otherActiveAdministrator;
}
