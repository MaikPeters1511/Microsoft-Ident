using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Application.Features.Session;

public static class CredentialGate
{
    /// <summary>Einzige Stelle, an der Passwörter und Codes mit Sperre und Zählung geprüft werden.</summary>
    public static async Task<(bool Passed, bool WasLocked)> TryAsync(AccountRef account, Func<Task<bool>> verify,
        bool resetFailuresOnSuccess, ICredentialService credentials, IMailOutbox outbox, AttemptSlot slot)
    {
        // Ohne Exklusivität sähen parallele Anfragen alle "nicht gesperrt" und prüften beliebig oft.
        var (passed, wasLocked, justLocked) = await credentials.ExclusiveAsync(account, async () =>
        {
            if (await credentials.IsLockedAsync(account)) return (false, true, false);
            var started = slot.Start();
            var verified = await verify();
            var locksNow = false;
            if (!verified) locksNow = await credentials.RegisterFailureAsync(account);
            else if (resetFailuresOnSuccess) await credentials.ResetFailuresAsync(account);
            // Gelungen oder nicht: Beide Wege belegen dasselbe Fenster. Auch eine gelungene Prüfung kann
            // abgelehnt werden (unbestätigt, gesperrt), und dann darf die Dauer nichts verraten.
            await slot.FillAsync(started);
            return (verified, false, locksNow);
        });

        // Außerhalb der Kontosperre, damit wartende Anfragen nicht unnötig blockieren.
        if (justLocked)
            await outbox.QueueAsync(new(AccountMailKind.LockedOut, account.Email, account.Language.Code, null));
        return (passed, wasLocked);
    }
}
