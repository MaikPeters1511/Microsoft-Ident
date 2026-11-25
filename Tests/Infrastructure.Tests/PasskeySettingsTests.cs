using App.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Tests;

public class PasskeySettingsTests
{
    private static IConfiguration Configuration(string? serverDomain = "app.test") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Passkeys:ServerDomain"] = serverDomain,
            ["App:PublicUrl"] = "https://app.test:4200",
        }).Build();

    private static IdentityPasskeyOptions Options()
    {
        var services = new ServiceCollection();
        services.AddAccountPasskeys(Configuration());
        return services.BuildServiceProvider().GetRequiredService<IOptions<IdentityPasskeyOptions>>().Value;
    }

    [Test]
    public async Task RelyingParty_IsConfigured_AndVerificationIsRequired()
    {
        var options = Options();

        await Assert.That(options.ServerDomain).IsEqualTo("app.test");
        await Assert.That(options.UserVerificationRequirement).IsEqualTo("required");
        await Assert.That(options.ResidentKeyRequirement).IsEqualTo("required");
    }

    // Ohne ServerDomain bestimmte der Host-Header die Relying-Party-ID.
    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task MissingServerDomain_StopsTheStart(string? domain)
    {
        await Assert.That(() => new ServiceCollection().AddAccountPasskeys(Configuration(domain)))
            .Throws<InvalidOperationException>();
    }

    [Test]
    [Arguments("https://app.test:4200", false, true)]
    [Arguments("https://app.test:4200", true, false)]
    [Arguments("https://app.test:4201", false, false)]
    [Arguments("https://app.test", false, false)]
    [Arguments("https://sub.app.test:4200", false, false)]
    [Arguments("http://app.test:4200", false, false)]
    [Arguments("https://evil.test", false, false)]
    public async Task OnlyTheOwnOrigin_IsAccepted(string origin, bool crossOrigin, bool expected)
    {
        var accepted = await Options().ValidateOrigin!(new PasskeyOriginValidationContext
        {
            Origin = origin, CrossOrigin = crossOrigin, TopOrigin = null, HttpContext = new DefaultHttpContext(),
        });

        await Assert.That(accepted).IsEqualTo(expected);
    }
}
