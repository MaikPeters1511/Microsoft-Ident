using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Administration;

/// <summary>Aus Admin:InitialEmail. Es gibt kein Standardpasswort: Das Konto registriert sich selbst.</summary>
public sealed record InitialAdministrator(EmailAddress? Email)
{
    public static InitialAdministrator From(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return new((EmailAddress?)null);
        return EmailAddress.TryCreate(configured, out var email)
            ? new(email)
            : throw new InvalidOperationException("Admin:InitialEmail ist keine gültige Adresse.");
    }
}

public record EnsureInitialAdministrator;

public static class EnsureInitialAdministratorHandler
{
    public static async Task Handle(EnsureInitialAdministrator command, InitialAdministrator configured,
        IAccountDirectory accounts, IAdministrationStore store)
    {
        if (configured.Email is not { } email
            || await accounts.FindByEmailAsync(email) is not { Confirmed: true, Blocked: false } account)
            return;

        await store.ExclusiveAsync(account.Id, async () =>
        {
            if (await store.HasAdministratorAsync()) return false;
            // Ohne zweiten Faktor könnte das Passwort allein ihn zum starken Administrator machen.
            if (await store.FindAsync(account.Id) is not { } details
                || !(details.TwoFactorEnabled || details.PasskeyCount > 0))
                return false;
            await store.GrantAdministratorAsync(account.Id);
            await store.RecordAsync(null, account.Id, AdminAction.GrantAdministrator);
            return true;
        });
    }
}
