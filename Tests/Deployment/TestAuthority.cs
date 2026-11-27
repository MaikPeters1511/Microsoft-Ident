using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace App.Deployment.Tests;

/// <summary>
/// Wegwerf-Zertifizierungsstelle je Testlauf mit eigener Sperrliste, die der Dienst "crl" per HTTP ausliefert.
/// Schlüssel liegen nur im temporären Ordner des Laufs.
/// </summary>
public sealed class TestAuthority : IDisposable
{
    private const string RevocationListUrl = "http://crl:8080/ca.crl";

    private readonly RSA _key = RSA.Create(2048);
    private readonly CertificateRevocationListBuilder _revocations = new();

    public X509Certificate2 Certificate { get; }

    public TestAuthority()
    {
        var request = new CertificateRequest("CN=App Test CA", _key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        Certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(2));
    }

    public (string Certificate, string Key) Issue(string name, bool revoked = false)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Certificate, true, false));
        request.CertificateExtensions.Add(
            CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([RevocationListUrl]));
        using var issued = request.Create(Certificate, DateTimeOffset.UtcNow.AddMinutes(-30),
            DateTimeOffset.UtcNow.AddDays(1), RandomNumberGenerator.GetBytes(12));
        if (revoked) _revocations.AddEntry(issued);
        return (issued.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem());
    }

    /// <summary>Die aktuelle Sperrliste (DER).</summary>
    public byte[] RevocationList() => _revocations.Build(
        Certificate, 1, DateTimeOffset.UtcNow.AddDays(1), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1,
        DateTimeOffset.UtcNow.AddMinutes(-30));

    public void Dispose()
    {
        Certificate.Dispose();
        _key.Dispose();
    }
}
