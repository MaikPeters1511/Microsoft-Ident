using System.Security.Claims;
using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace App.Infrastructure.Tests;

public class BlockedSessionTests
{
    // Ohne diese Prüfung bliebe eine Sitzung bestehen, die während der Sperrung ein neues Cookie erhält.
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task SessionRevalidation_RejectsBlockedAccounts_EvenWithCurrentStamp(bool blocked, bool survives)
    {
        var user = new ApplicationUser
        {
            Id = "1", SecurityStamp = "s", BlockedAt = blocked ? DateTimeOffset.UnixEpoch : null,
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IUserStore<ApplicationUser>>(new StampStore(user));
        services.AddAccountIdentity();
        services.AddAccountSessions(new ConfigurationBuilder().Build());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Options.ClaimsIdentity;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(options.UserIdClaimType, "1"), new Claim(options.SecurityStampClaimType, "s")],
            IdentityConstants.ApplicationScheme));

        var valid = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>()
            .ValidateSecurityStampAsync(principal);

        await Assert.That(valid is not null).IsEqualTo(survives);
    }

    private sealed class StampStore(ApplicationUser user) : IUserSecurityStampStore<ApplicationUser>
    {
        public Task<ApplicationUser?> FindByIdAsync(string id, CancellationToken ct) => Task.FromResult<ApplicationUser?>(user);
        public Task<string> GetUserIdAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.Id);
        public Task<string?> GetSecurityStampAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.SecurityStamp);
        public Task SetSecurityStampAsync(ApplicationUser u, string s, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(ApplicationUser u, string? n, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(ApplicationUser u, string? n, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
        public Task<ApplicationUser?> FindByNameAsync(string n, CancellationToken ct) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
