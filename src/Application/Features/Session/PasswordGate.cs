using App.Application.Abstractions;

namespace App.Application.Features.Session;

public static class PasswordGate
{
    public static async Task<bool> PassesAsync(AccountRef account, string password,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox, AttemptSlot slot)
    {
        // Bei aktiver 2FA darf das Passwort allein den Zähler nicht zurücksetzen: Sonst ließen sich
        // mit bekanntem Passwort unbegrenzt Codes raten. Zurückgesetzt wird erst nach dem zweiten Faktor.
        var (passed, wasLocked) = await CredentialGate.TryAsync(account,
            () => credentials.CheckPasswordAsync(account, password),
            resetFailuresOnSuccess: !account.TwoFactorEnabled, credentials, outbox, slot);
        if (wasLocked) accounts.SpendPasswordHashTime(password);
        return passed;
    }
}
