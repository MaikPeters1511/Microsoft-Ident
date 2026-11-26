using App.Application.Abstractions;
using App.Domain.Accounts;
using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace App.Infrastructure.Tests;

public class SessionStartTests
{
    // Zwischen Prüfung und Sitzungsbeginn kann ein Passwort-Reset oder eine Sperre wirksam werden.
    [Test]
    [Arguments("aktuell", false, true)]
    [Arguments("veraltet", false, false)]
    [Arguments("aktuell", true, false)]
    public async Task Session_StartsOnlyForTheVerifiedState(string verified, bool blocked, bool expected)
    {
        var user = new ApplicationUser
        {
            Id = "1", UserName = "a@example.test", SecurityStamp = "aktuell",
            BlockedAt = blocked ? DateTimeOffset.UnixEpoch : null,
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IUserStore<ApplicationUser>>(new BlockedSessionTests.StampStore(user));
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql("Host=unbenutzt"));
        services.AddAccountIdentity();
        services.AddAccountSessions(new ConfigurationBuilder().Build());
        services.AddScoped<ISessionService, SessionService>();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;

        var started = await scope.ServiceProvider.GetRequiredService<ISessionService>()
            .StartAsync("1", SignInMethod.Password, verified);

        await Assert.That(started).IsEqualTo(expected);
        await Assert.That(context.Response.Headers.SetCookie.ToString().Contains("__Host-session=")).IsEqualTo(expected);
    }
}
