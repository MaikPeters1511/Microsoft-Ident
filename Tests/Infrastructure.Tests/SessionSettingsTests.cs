using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Tests;

public class SessionSettingsTests
{
    private static ServiceProvider Build(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IUserStore<ApplicationUser>, ConfirmationTokenTests.SingleUserStore>();
        services.AddAccountIdentity();
        services.AddAccountSessions(new ConfigurationBuilder().Build());
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task FiveFailures_LockForFifteenMinutes()
    {
        await using var provider = Build();

        var lockout = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;

        await Assert.That(lockout.MaxFailedAccessAttempts).IsEqualTo(5);
        await Assert.That(lockout.DefaultLockoutTimeSpan).IsEqualTo(TimeSpan.FromMinutes(15));
        await Assert.That(lockout.AllowedForNewUsers).IsTrue();
    }

    [Test]
    public async Task SessionCookie_IsHardened_AndSlidesForEightHours()
    {
        await using var provider = Build();

        var options = provider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);

        await Assert.That(options.Cookie.Name).IsEqualTo("__Host-session");
        await Assert.That(options.Cookie.HttpOnly).IsTrue();
        await Assert.That(options.Cookie.SecurePolicy).IsEqualTo(CookieSecurePolicy.Always);
        await Assert.That(options.Cookie.SameSite).IsEqualTo(SameSiteMode.Strict);
        await Assert.That(options.Cookie.Path).IsEqualTo("/");
        await Assert.That(options.ExpireTimeSpan).IsEqualTo(TimeSpan.FromHours(8));
        await Assert.That(options.SlidingExpiration).IsTrue();
    }

    // Die Redirect-Events dürfen die Prüfung des Security Stamps nicht verdrängen.
    [Test]
    public async Task SessionCookie_KeepsSecurityStampValidation()
    {
        await using var provider = Build();

        var options = provider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);

        await Assert.That(options.Events.OnValidatePrincipal.Method.DeclaringType)
            .IsEqualTo(typeof(SecurityStampValidator));
    }

    [Test]
    public async Task SessionsEnd_WithinOneMinute_AfterStampChange()
    {
        await using var provider = Build();

        var interval = provider.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value.ValidationInterval;

        await Assert.That(interval).IsEqualTo(TimeSpan.FromMinutes(1));
    }

    [Test]
    public async Task ResetLink_IsValidForOneHour_AndExpires()
    {
        await using var defaults = Build();
        await Assert.That(defaults.GetRequiredService<IOptions<PasswordResetTokenOptions>>().Value.TokenLifespan)
            .IsEqualTo(TimeSpan.FromHours(1));

        await using var provider = Build(services =>
            services.Configure<PasswordResetTokenOptions>(o => o.TokenLifespan = TimeSpan.FromSeconds(1)));
        using var scope = provider.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser();
        var token = await users.GenerateUserTokenAsync(user, PasswordResetTokenProvider.Name, "ResetPassword");
        await Task.Delay(TimeSpan.FromSeconds(2));

        await Assert.That(await users.VerifyUserTokenAsync(user, PasswordResetTokenProvider.Name, "ResetPassword", token))
            .IsFalse();
    }

    [Test]
    public async Task PendingSecondFactor_IsShortLivedAndHardened()
    {
        await using var provider = Build();

        var options = provider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.TwoFactorUserIdScheme);

        await Assert.That(options.Cookie.Name).IsEqualTo("__Host-2fa");
        await Assert.That(options.Cookie.HttpOnly).IsTrue();
        await Assert.That(options.Cookie.SecurePolicy).IsEqualTo(CookieSecurePolicy.Always);
        await Assert.That(options.Cookie.SameSite).IsEqualTo(SameSiteMode.Strict);
        await Assert.That(options.ExpireTimeSpan).IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(options.SlidingExpiration).IsFalse();
    }

    // Die Spec verlangt, dass Sitzungen binnen 1 Minute enden; keine Einstellung darf das lockern.
    [Test]
    public async Task ALongerRevalidationInterval_IsRefused()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Auth:SecurityStampInterval", "00:01:01")]).Build();

        await Assert.That(() => new ServiceCollection().AddAccountSessions(configuration))
            .Throws<InvalidOperationException>();
    }

    // Ohne diesen Store legt Identity 2FA-Schlüssel und Codes im Klartext ab.
    [Test]
    public async Task UserTokens_AreStoredThroughTheProtectingStore()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["Passkeys:ServerDomain"] = "app.test";
        builder.Configuration["App:PublicUrl"] = "https://app.test";
        builder.AddInfrastructure();
        await using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var store = scope.ServiceProvider.GetRequiredService<IUserStore<ApplicationUser>>();

        await Assert.That(store.GetType()).IsEqualTo(typeof(ProtectedUserStore));
    }
}
