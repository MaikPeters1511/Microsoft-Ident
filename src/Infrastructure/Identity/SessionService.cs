using App.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

public sealed class SessionService(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users)
    : ISessionService
{
    public async Task StartAsync(string accountId)
    {
        var user = await users.FindByIdAsync(accountId)
            ?? throw new InvalidOperationException("Konto nicht gefunden.");
        await signIn.SignInAsync(user, isPersistent: false);
    }

    public Task EndAsync() => signIn.SignOutAsync();
}
