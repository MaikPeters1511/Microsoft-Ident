using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.Session;

/// <summary>Einzige Stelle, an der ein Passwort eines vorhandenen Kontos geprüft wird.</summary>
public static class PasswordGate
{
    public static async Task<bool> PassesAsync(AccountRef account, string password,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox)
    {
        // Ohne Exklusivität sähen parallele Anfragen alle "nicht gesperrt" und prüften beliebig viele Passwörter.
        var (passed, wasLocked, justLocked) = await credentials.ExclusiveAsync(account, async () =>
        {
            if (await credentials.IsLockedAsync(account)) return (false, true, false);
            if (!await credentials.CheckPasswordAsync(account, password))
                return (false, false, await credentials.RegisterFailureAsync(account));
            await credentials.ResetFailuresAsync(account);
            return (true, false, false);
        });

        // Außerhalb der Kontosperre, damit wartende Anfragen nicht unnötig blockieren.
        if (wasLocked) accounts.SpendPasswordHashTime(password);
        if (justLocked)
            await outbox.QueueAsync(new(AccountMailKind.LockedOut, account.Email, account.Language.Code, null));
        return passed;
    }
}
