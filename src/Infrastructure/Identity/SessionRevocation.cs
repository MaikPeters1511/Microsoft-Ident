using App.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

/// <summary>Ein neuer Security Stamp beendet Sitzungen, offene zweite Faktoren und Links des Kontos.</summary>
public sealed class SessionRevocation(UserManager<ApplicationUser> users) : ISessionRevocation
{
    public async Task RevokeAsync(string accountId)
    {
        var user = await users.FindByIdAsync(accountId) ?? throw new InvalidOperationException("Konto nicht gefunden.");
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
            throw new InvalidOperationException("Die Sitzungen konnten nicht beendet werden.");
    }
}
