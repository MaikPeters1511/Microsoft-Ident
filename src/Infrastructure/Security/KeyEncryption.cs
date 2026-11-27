using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;

namespace App.Infrastructure.Security;

/// <summary>Zertifikate, mit denen die Data-Protection-Schlüssel verschlüsselt werden. Inhalte nie ausgeben.</summary>
public static class KeyEncryption
{
    public const string CertificateSetting = "DataProtection:Certificate";
    public const string KeySetting = "DataProtection:CertificateKey";
    public const string PreviousSetting = "DataProtection:PreviousCertificates";

    public static X509Certificate2? Current(IConfiguration configuration)
    {
        var (certificate, key) = (configuration[CertificateSetting], configuration[KeySetting]);
        if (string.IsNullOrWhiteSpace(certificate) && string.IsNullOrWhiteSpace(key)) return null;
        return Load(certificate ?? "", key ?? "", $"{CertificateSetting} mit {KeySetting}");
    }

    /// <summary>Eine Datei mit Zertifikaten und Schlüsseln; das n-te Zertifikat gehört zum n-ten Schlüssel.</summary>
    public static X509Certificate2[] Previous(IConfiguration configuration)
    {
        var text = configuration[PreviousSetting];
        if (string.IsNullOrWhiteSpace(text)) return [];
        var certificates = new List<string>();
        var keys = new List<string>();
        var rest = text.AsSpan();
        while (PemEncoding.TryFind(rest, out var fields))
        {
            var label = rest[fields.Label];
            if (label is "CERTIFICATE") certificates.Add(rest[fields.Location].ToString());
            else if (label.EndsWith("PRIVATE KEY")) keys.Add(rest[fields.Location].ToString());
            rest = rest[fields.Location.End..];
        }
        if (certificates.Count == 0 || certificates.Count != keys.Count) throw Unusable(PreviousSetting);
        return [.. certificates.Zip(keys, (c, k) => Load(c, k, PreviousSetting))];
    }

    private static X509Certificate2 Load(string certificate, string key, string setting)
    {
        try
        {
            var loaded = X509Certificate2.CreateFromPem(certificate, key);
            using var rsa = loaded.GetRSAPrivateKey();
            return rsa is null ? throw Unusable(setting) : loaded;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            throw Unusable(setting);
        }
    }

    private static InvalidOperationException Unusable(string setting) =>
        new($"{setting}: kein gültiges RSA-Zertifikat mit passendem privaten Schlüssel (PEM, ohne Passwort).");
}
