using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Identity;

public sealed class AccountSignInManager(UserManager<ApplicationUser> users, IHttpContextAccessor accessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claims, IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(users, accessor, claims, options, logger, schemes, confirmation)
{
    private const string Rejected = "app.sessionRejected";

    public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
    {
        var user = await base.ValidateSecurityStampAsync(principal) is { BlockedAt: null, DeletionDueAt: null } found ? found : null;
        if (user is null) Context.Items[Rejected] = true;
        return user;
    }

    // Eine abgelehnte Sitzung beendet nur sich selbst. Ein begonnener Anmeldevorgang gehört nicht zu ihr: Der offene
    // zweite Faktor hängt selbst am Security Stamp, der Passkey-Vorgang ist eine einmalige Challenge.
    // Wer sich abmeldet, verwirft weiterhin alles.
    public override Task SignOutAsync() => Context.Items.ContainsKey(Rejected)
        ? Context.SignOutAsync(IdentityConstants.ApplicationScheme)
        : base.SignOutAsync();
}
