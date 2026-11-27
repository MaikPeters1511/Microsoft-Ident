using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using App.Infrastructure.Security;
using Microsoft.Extensions.Configuration;

namespace App.Infrastructure.Tests;

public class KeyEncryptionTests
{
    private static (string Certificate, string Key) Pem(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return (certificate.ExportCertificatePem(), rsa.ExportPkcs8PrivateKeyPem());
    }

    private static IConfiguration Settings(string? certificate, string? key, string? previous = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [KeyEncryption.CertificateSetting] = certificate, [KeyEncryption.KeySetting] = key,
            [KeyEncryption.PreviousSetting] = previous,
        }).Build();

    [Test]
    public async Task WithoutSettings_ThereIsNoCertificate()
    {
        await Assert.That(KeyEncryption.Current(Settings(null, null))).IsNull();
        await Assert.That(KeyEncryption.Previous(Settings(null, null, ""))).IsEmpty();
    }

    [Test]
    public async Task CertificateAndKey_AreLoaded()
    {
        var pem = Pem("jetzt");

        var certificate = KeyEncryption.Current(Settings(pem.Certificate, pem.Key));

        await Assert.That(certificate!.HasPrivateKey).IsTrue();
        await Assert.That(certificate.Subject).IsEqualTo("CN=jetzt");
    }

    [Test]
    public async Task PreviousCertificates_AreReadInOrder()
    {
        var (a, b) = (Pem("alt-1"), Pem("alt-2"));
        var file = string.Join('\n', a.Certificate, a.Key, b.Certificate, b.Key);

        var previous = KeyEncryption.Previous(Settings(null, null, file));

        await Assert.That(previous.Select(c => c.Subject)).IsEquivalentTo(["CN=alt-1", "CN=alt-2"]);
    }

    [Test]
    [Arguments("foreign-key")]
    [Arguments("no-key")]
    [Arguments("garbage")]
    public async Task UnusableCurrentCertificate_IsReported_WithoutContent(string kind)
    {
        var (a, b) = (Pem("a"), Pem("b"));
        var settings = kind switch
        {
            "foreign-key" => Settings(a.Certificate, b.Key),
            "no-key" => Settings(a.Certificate, null),
            _ => Settings("geheimer-inhalt", "geheimer-schluessel"),
        };

        var error = Assert.Throws<InvalidOperationException>(() => KeyEncryption.Current(settings));

        await Assert.That(error.Message).Contains(KeyEncryption.CertificateSetting);
        await Assert.That(error.Message).DoesNotContain("geheim").And.DoesNotContain("BEGIN");
    }

    [Test]
    public async Task PreviousCertificateWithoutKey_IsReported()
    {
        var a = Pem("a");

        var error = Assert.Throws<InvalidOperationException>(
            () => KeyEncryption.Previous(Settings(null, null, a.Certificate)));

        await Assert.That(error.Message).Contains(KeyEncryption.PreviousSetting);
    }
}
