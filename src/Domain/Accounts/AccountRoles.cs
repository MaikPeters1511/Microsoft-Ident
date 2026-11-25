namespace App.Domain.Accounts;

/// <summary>Feste Rollen. Gespeichert wird nur Administrator; Benutzer ist jedes Konto per Definition.</summary>
public static class AccountRoles
{
    public const string User = "User";
    public const string Administrator = "Administrator";

    public static IReadOnlyList<string> For(bool isAdministrator) =>
        isAdministrator ? [User, Administrator] : [User];
}
