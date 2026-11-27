using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography.X509Certificates;

namespace App.Api.Tests;

public class KeyRingTests
{
    private static string ExistingKeys((string Certificate, string Key) pem)
    {
        var folder = Directory.CreateTempSubdirectory("app-tests-ring-").FullName;
        using var certificate = X509Certificate2.CreateFromPem(pem.Certificate, pem.Key);
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName("App").PersistKeysToFileSystem(new DirectoryInfo(folder))
            .ProtectKeysWithCertificate(certificate).UnprotectKeysWithAnyCertificate(certificate);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("wert");
        return folder;
    }

    private static WebApplicationFactory<Program> Factory(
        string folder, (string Certificate, string Key) current, string previous = "") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseProductionSettings()
            .UseSetting("DataProtection:KeysPath", folder)
            .UseSetting("DataProtection:Certificate", current.Certificate)
            .UseSetting("DataProtection:CertificateKey", current.Key)
            .UseSetting("DataProtection:PreviousCertificates", previous));

    [Test]
    public async Task WrongCertificate_StopsTheStart_WithoutCreatingKeys()
    {
        var old = ProductionDefaults.NewCertificate("alt");
        var folder = ExistingKeys(old);
        var before = Directory.GetFiles(folder);
        var other = ProductionDefaults.NewCertificate("fremd");
        await using var factory = Factory(folder, other);

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        await Assert.That(error.Message).Contains("DataProtection:Certificate");
        await Assert.That(error.Message).DoesNotContain("BEGIN");
        await Assert.That(Directory.GetFiles(folder)).IsEquivalentTo(before);
    }

    [Test]
    public async Task PreviousCertificate_KeepsOldKeysReadable()
    {
        var old = ProductionDefaults.NewCertificate("alt");
        var folder = ExistingKeys(old);
        var next = ProductionDefaults.NewCertificate("neu");
        await using var factory = Factory(folder, next, old.Certificate + "\n" + old.Key);

        using var client = factory.CreateClient();

        await Assert.That(client).IsNotNull();
    }

    [Test]
    public async Task ExpiredCertificate_KeepsOldKeysReadable()
    {
        var expired = ProductionDefaults.NewCertificate("abgelaufen", fromDays: -400, toDays: -30);
        await using var factory = Factory(ExistingKeys(expired), expired);

        using var client = factory.CreateClient();

        await Assert.That(client).IsNotNull();
    }
}
