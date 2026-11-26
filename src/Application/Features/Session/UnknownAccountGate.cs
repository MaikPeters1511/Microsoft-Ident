using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Session;

public static class UnknownAccountGate
{
    /// <summary>
    /// Dieselbe Folge wie bei einem vorhandenen Konto, damit die Dauer nichts über dessen Existenz verrät.
    /// </summary>
    public static async Task SpendAsync(
        EmailAddress email, string password, IAccountDirectory accounts, IUnknownSignInStore unknown, AttemptSlot slot)
    {
        var wasLocked = await unknown.ExclusiveAsync(email, async () =>
        {
            if (await unknown.IsLockedAsync(email)) return true;
            var started = slot.Start();
            accounts.SpendPasswordHashTime(password);
            await unknown.RegisterFailureAsync(email);
            await slot.FillAsync(started);
            return false;
        });
        // Wie beim gesperrten Konto: außerhalb der Sperre.
        if (wasLocked) accounts.SpendPasswordHashTime(password);
    }
}
