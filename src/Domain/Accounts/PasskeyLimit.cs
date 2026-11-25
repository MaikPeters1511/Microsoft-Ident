namespace App.Domain.Accounts;

public static class PasskeyLimit
{
    public const int PerAccount = 10;

    public static bool CanAdd(int existing) => existing < PerAccount;
}
