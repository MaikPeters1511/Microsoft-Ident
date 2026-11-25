namespace App.Domain.Accounts;

/// <summary>Sonst könnte das Passwort allein einen neuen starken Faktor einrichten oder den alten entfernen.</summary>
public static class FactorProtection
{
    public static bool RequiresStrongSignIn(bool isAdministrator, bool hasPasskey, bool hasTwoFactor) =>
        isAdministrator && (hasPasskey || hasTwoFactor);
}
