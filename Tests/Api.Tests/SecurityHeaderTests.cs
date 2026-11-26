using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class SecurityHeaderTests
{
    private static readonly WebApplicationFactoryClientOptions Https = new() { BaseAddress = new Uri("https://localhost") };

    [Test]
    [Arguments("/api/auth/antiforgery")]
    [Arguments("/api/auth/me")]
    [Arguments("/gibt-es-nicht")]
    public async Task EveryResponse_CarriesProtectiveHeaders(string path)
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(Https);

        var response = await client.GetAsync(path);

        string Header(string name) => response.Headers.TryGetValues(name, out var values) ? string.Join(",", values)
            : response.Content.Headers.TryGetValues(name, out values) ? string.Join(",", values) : "";
        await Assert.That(Header("X-Content-Type-Options")).IsEqualTo("nosniff");
        await Assert.That(Header("Referrer-Policy")).IsEqualTo("no-referrer");
        await Assert.That(Header("X-Frame-Options")).IsEqualTo("DENY");
        await Assert.That(Header("Content-Security-Policy")).IsEqualTo("default-src 'none'; frame-ancestors 'none'");
        if (path.StartsWith("/api", StringComparison.Ordinal))
            await Assert.That(Header("Cache-Control")).Contains("no-store");
    }

    [Test]
    public async Task OutsideDevelopment_ARaisedRateLimitStopsTheStart()
    {
        // Grundkonfiguration mitgeben: appsettings.Development.json gilt hier nicht, und ohne sie
        // scheiterte der Start schon aus anderem Grund.
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("App:PublicUrl", "https://app.test").UseSetting("Passkeys:ServerDomain", "app.test")
            .UseSetting("DataProtection:KeysPath", Path.Combine(Path.GetTempPath(), "app-tests-keys"))
            .UseSetting("RateLimit:PermitLimit", "21"));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient(Https));

        await Assert.That(error.Message).Contains("RateLimit:PermitLimit");
    }
}
