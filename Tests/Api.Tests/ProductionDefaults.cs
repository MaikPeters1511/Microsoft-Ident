using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using App.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Wolverine;

namespace App.Api.Tests;

/// <summary>Vollständige Einstellungen für Tests, die die API wie im Betrieb starten. Alle Werte sind erfunden.</summary>
internal static class ProductionDefaults
{
    public static (string Certificate, string Key) NewCertificate(string name, int fromDays = -1, int toDays = 30)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(fromDays), DateTimeOffset.UtcNow.AddDays(toDays));
        return (certificate.ExportCertificatePem(), rsa.ExportPkcs8PrivateKeyPem());
    }

    private static readonly (string Certificate, string Key) KeyCertificate = NewCertificate("app-tests");
    private static readonly string KeysPath = Directory.CreateTempSubdirectory("app-tests-keys-").FullName;

    public static Dictionary<string, string?> Settings() => new()
    {
        ["App:PublicUrl"] = "https://app.intern.example", ["Passkeys:ServerDomain"] = "app.intern.example",
        ["AllowedHosts"] = "app.intern.example", ["ConnectionStrings:appdb"] = "Host=db;Password=sehr-geheim;SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt",
        ["Smtp:Endpoint"] = "tcp://mail.intern.example:587", ["Smtp:From"] = "app@intern.example",
        ["DataProtection:KeysPath"] = KeysPath,
        ["DataProtection:Certificate"] = KeyCertificate.Certificate,
        ["DataProtection:CertificateKey"] = KeyCertificate.Key,
        ["Proxy:Address"] = "172.30.0.10",
    };

    public static IWebHostBuilder UseProductionSettings(this IWebHostBuilder builder, string? without = null)
    {
        builder.UseEnvironment("Production");
        // Ohne Datenbank bleibt die Zustellung im Arbeitsspeicher; sonst scheiterte schon der Start.
        builder.ConfigureTestServices(services =>
        {
            services.DisableAllWolverineMessagePersistence();
            foreach (var check in services.Where(s => s.ImplementationType == typeof(RestoreCheck)).ToList())
                services.Remove(check);
        });
        foreach (var (key, value) in Settings())
            if (key != without) builder.UseSetting(key, value);
        return builder;
    }
}
