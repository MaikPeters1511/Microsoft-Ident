namespace App.Domain.Accounts;

/// <summary>Sicherheitsrelevante Änderungen verlangen eine frische Anmeldung.</summary>
public static class RecentAuthentication
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public static bool IsRecent(DateTimeOffset authenticatedAt, DateTimeOffset now) =>
        now - authenticatedAt is var age && age >= TimeSpan.Zero && age <= Window;
}
