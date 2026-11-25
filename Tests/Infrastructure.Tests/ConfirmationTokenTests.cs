using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Tests;

public class ConfirmationTokenTests
{
    private static ServiceProvider Build(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IUserStore<ApplicationUser>, SingleUserStore>();
        services.AddAccountIdentity();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static Task<string> CreateAsync(UserManager<ApplicationUser> users, ApplicationUser user) =>
        users.GenerateUserTokenAsync(user, ConfirmationTokenProvider.Name, "EmailConfirmation");

    private static Task<bool> VerifyAsync(UserManager<ApplicationUser> users, ApplicationUser user, string token) =>
        users.VerifyUserTokenAsync(user, ConfirmationTokenProvider.Name, "EmailConfirmation", token);

    [Test]
    public async Task ConfirmationLink_IsValidFor24Hours()
    {
        await using var provider = Build();

        var lifespan = provider.GetRequiredService<IOptions<ConfirmationTokenOptions>>().Value.TokenLifespan;

        await Assert.That(lifespan).IsEqualTo(TimeSpan.FromHours(24));
    }

    // Identity folgt hier nicht dem TimeProvider, deshalb kurze Laufzeit und echte Wartezeit.
    [Test]
    public async Task ExpiredToken_IsRejected()
    {
        await using var provider = Build(services =>
            services.Configure<ConfirmationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromSeconds(1)));
        using var scope = provider.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser();
        var token = await CreateAsync(users, user);
        await Assert.That(await VerifyAsync(users, user, token)).IsTrue();

        await Task.Delay(TimeSpan.FromSeconds(2));

        await Assert.That(await VerifyAsync(users, user, token)).IsFalse();
    }

    [Test]
    public async Task Password_RequiresOnlyTwelveCharacters()
    {
        await using var provider = Build();

        var password = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        await Assert.That(password.RequiredLength).IsEqualTo(12);
        await Assert.That(password.RequiredUniqueChars).IsEqualTo(1);
        await Assert.That(password.RequireDigit || password.RequireLowercase
            || password.RequireUppercase || password.RequireNonAlphanumeric).IsFalse();
    }

    internal sealed class SingleUserStore : IUserStore<ApplicationUser>
    {
        public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.Id);
        public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.UserName);
        public Task SetUserNameAsync(ApplicationUser user, string? name, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(ApplicationUser user, string? name, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<ApplicationUser?> FindByIdAsync(string id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ApplicationUser?> FindByNameAsync(string name, CancellationToken ct) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
