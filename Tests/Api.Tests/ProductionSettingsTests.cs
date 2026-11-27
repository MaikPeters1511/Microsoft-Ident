using System.Net;
using App.Api.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class ProductionSettingsTests
{
    private static Dictionary<string, string?> Complete() => ProductionDefaults.Settings();

    private static InvalidOperationException Failure(string key, string? value)
    {
        var settings = Complete();
        settings[key] = value;
        return Assert.Throws<InvalidOperationException>(() => ProductionSettings.Ensure(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build()));
    }

    [Test]
    [Arguments("App:PublicUrl", null)]
    [Arguments("App:PublicUrl", "http://app.intern.example")]
    [Arguments("App:PublicUrl", "kein-url")]
    [Arguments("Passkeys:ServerDomain", null)]
    [Arguments("AllowedHosts", null)]
    [Arguments("AllowedHosts", "*")]
    [Arguments("AllowedHosts", "app.intern.example;*")]
    [Arguments("AllowedHosts", "anderer.intern.example")]
    [Arguments("ConnectionStrings:appdb", " ")]
    [Arguments("Smtp:Endpoint", null)]
    [Arguments("Smtp:Endpoint", "mail ohne schema")]
    [Arguments("Smtp:From", null)]
    [Arguments("Smtp:From", "keine-adresse")]
    [Arguments("Smtp:Security", "None")]
    [Arguments("DataProtection:KeysPath", " ")]
    [Arguments("DataProtection:Certificate", null)]
    [Arguments("DataProtection:CertificateKey", null)]
    [Arguments("DataProtection:Certificate", "sehr-geheim-aber-kein-zertifikat")]
    [Arguments("DataProtection:PreviousCertificates", "sehr-geheim-aber-kein-zertifikat")]
    [Arguments("Proxy:Address", null)]
    [Arguments("Proxy:Address", "eingang")]
    public async Task MissingSettings_StopTheStart(string key, string? value)
    {
        var message = Failure(key, value).Message;

        await Assert.That(message).Contains(key);
        await Assert.That(message).DoesNotContain("sehr-geheim");
    }

    [Test]
    [Arguments("Host=db;Password=sehr-geheim")]
    [Arguments("Host=db;Password=sehr-geheim;SSL Mode=Require;Root Certificate=/ca.crt")]
    [Arguments("Host=db;Password=sehr-geheim;SSL Mode=VerifyCA;Root Certificate=/ca.crt")]
    [Arguments("Host=db;Password=sehr-geheim;SSL Mode=VerifyFull")]
    [Arguments("Host=db;Password=sehr-geheim;Unbekannt=1")]
    public async Task UnverifiedDatabaseConnection_StopsTheStart(string connection)
    {
        var message = Failure("ConnectionStrings:appdb", connection).Message;

        await Assert.That(message).Contains("ConnectionStrings:appdb");
        await Assert.That(message).DoesNotContain("sehr-geheim");
    }

    [Test]
    [Arguments("https://192.168.1.20")]
    [Arguments("https://[fd00::1]")]
    public async Task IpAddress_StopsTheStart(string url) =>
        await Assert.That(Failure("App:PublicUrl", url).Message).Contains("IP-Adresse");

    [Test]
    [Arguments("andere.example")]
    [Arguments("example")]
    [Arguments("www.app.intern.example")]
    [Arguments("pp.intern.example")]
    public async Task ForeignPasskeyDomain_StopsTheStart(string domain) =>
        await Assert.That(Failure("Passkeys:ServerDomain", domain).Message).Contains("Passkeys:ServerDomain");

    [Test]
    [Arguments("Smtp:User", "app")]
    [Arguments("Smtp:Password", "sehr-geheim")]
    public async Task IncompleteMailCredentials_StopTheStart(string key, string value)
    {
        var message = Failure(key, value).Message;

        await Assert.That(message).Contains("Smtp:User").And.Contains("Smtp:Password");
        await Assert.That(message).DoesNotContain("sehr-geheim");
    }

    [Test]
    [Arguments("Passkeys:ServerDomain", "intern.example")]
    [Arguments("App:PublicUrl", "https://app.intern.example:8443")]
    [Arguments("Smtp:Security", "Tls")]
    [Arguments("Smtp:Security", "")]
    [Arguments("Smtp:User", "")]
    public void AllowedVariants_AreAccepted(string key, string value)
    {
        var settings = Complete();
        settings[key] = value;
        ProductionSettings.Ensure(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    [Test]
    public async Task OutsideDevelopment_TheApplicationChecksThem()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseProductionSettings(without: "DataProtection:KeysPath"));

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
