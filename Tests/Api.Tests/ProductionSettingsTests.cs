using System.Net;
using App.Api.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class ProductionSettingsTests
{
    private static IConfiguration Settings(string? hosts, string? keys) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AllowedHosts"] = hosts, ["DataProtection:KeysPath"] = keys,
        }).Build();

    [Test]
    [Arguments(null, "/schluessel", "AllowedHosts")]
    [Arguments(" ", "/schluessel", "AllowedHosts")]
    [Arguments("*", "/schluessel", "AllowedHosts")]
    [Arguments("app.test;*", "/schluessel", "AllowedHosts")]
    [Arguments("app.test", null, "DataProtection:KeysPath")]
    [Arguments("app.test", " ", "DataProtection:KeysPath")]
    public async Task MissingSettings_StopTheStart(string? hosts, string? keys, string named)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ProductionSettings.Ensure(Settings(hosts, keys)));

        await Assert.That(error.Message).Contains(named);
    }

    [Test]
    public void CompleteSettings_AreAccepted() => ProductionSettings.Ensure(Settings("app.test", "/schluessel"));

    [Test]
    public async Task OutsideDevelopment_TheApplicationChecksThem()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("App:PublicUrl", "https://app.test").UseSetting("Passkeys:ServerDomain", "app.test")
            .UseSetting("AllowedHosts", "localhost"));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        await Assert.That(error.Message).Contains("DataProtection:KeysPath");
    }

    [Test]
    [Arguments("https://localhost", HttpStatusCode.NoContent)]
    [Arguments("https://fremd.example", HttpStatusCode.BadRequest)]
    public async Task ForeignHostNames_AreRejected(string address, HttpStatusCode expected)
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri(address) });

        var response = await client.GetAsync("/api/auth/antiforgery");

        await Assert.That(response.StatusCode).IsEqualTo(expected);
    }
}
