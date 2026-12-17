namespace App.Domain.Accounts;

/// <summary>Sonst könnte das Passwort allein einen neuen starken Faktor einrichten oder den alten entfernen.</summary>
public static class FactorProtection
{
    public static bool RequiresStrongSignIn(bool isAdministrator, bool hasPasskey, bool hasTwoFactor) =>
        isAdministrator && (hasPasskey || hasTwoFactor);

    /// <summary>
    /// Daten abrufen oder das Konto löschen: Hat das Konto einen starken Faktor, darf das Passwort allein nicht genügen.
    /// Ein Konto nur mit Passwort kann nie stark angemeldet sein; für dieses genügt die frische Anmeldung.
    /// </summary>
    public static bool RequiresStrongSignInForSensitiveData(bool hasPasskey, bool hasTwoFactor) =>
        hasPasskey || hasTwoFactor;

    /// <summary>Ein Administrator behält immer mindestens einen Passkey oder 2FA.</summary>
    public static bool WouldRemoveLastFactor(bool isAdministrator, int passkeysAfter, bool twoFactorAfter) =>
        isAdministrator && passkeysAfter == 0 && !twoFactorAfter;
}
