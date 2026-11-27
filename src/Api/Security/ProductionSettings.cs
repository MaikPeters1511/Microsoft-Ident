using System.Net;
using App.Infrastructure.Database;
using App.Infrastructure.Security;

namespace App.Api.Security;

/// <summary>Einstellungen, ohne die die Anwendung außerhalb der Entwicklung nicht starten darf.</summary>
public static class ProductionSettings
{
    public static void Ensure(IConfiguration configuration)
    {
        // Gesammelt, damit der Betrieb nicht für jeden Fehler neu starten muss. Nie Werte ausgeben.
        var problems = new List<string>();
        string? Required(string key)
        {
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value)) return value;
            problems.Add($"{key} fehlt.");
            return null;
        }

        var publicUrl = Required("App:PublicUrl");
        Uri? url = null;
        if (publicUrl is not null)
        {
            if (!Uri.TryCreate(publicUrl, UriKind.Absolute, out url) || url.Scheme != Uri.UriSchemeHttps)
                (url, _) = (null, Add("App:PublicUrl muss eine HTTPS-Adresse sein."));
            else if (url.HostNameType != UriHostNameType.Dns)
                (url, _) = (null, Add("App:PublicUrl darf keine IP-Adresse sein; Passkeys brauchen einen Namen."));
        }

        var domain = Required("Passkeys:ServerDomain");
        if (url is not null && domain is not null && !Covers(domain, url.Host))
            Add("Passkeys:ServerDomain muss der Hostname aus App:PublicUrl oder eine übergeordnete Domain sein.");

        var hosts = Required("AllowedHosts")?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // Mit "*" nähme die Anwendung jeden Host-Header an.
        if (hosts is not null && (hosts.Contains("*")
            || (url is not null && !hosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase))))
            Add("AllowedHosts muss den Hostnamen aus App:PublicUrl nennen, ohne *.");

        if (Required("ConnectionStrings:appdb") is { } connection && DatabaseConnection.Problem(connection) is { } unverified)
            Add(unverified);
        // Ohne dauerhaften Speicher wären 2FA-Schlüssel und Sitzungen nach einem Neustart verloren.
        Required("DataProtection:KeysPath");
        var hasCertificate = Required(KeyEncryption.CertificateSetting) is not null;
        if (Required(KeyEncryption.KeySetting) is not null && hasCertificate)
            Check(() => _ = KeyEncryption.Current(configuration));
        Check(() => _ = KeyEncryption.Previous(configuration));

        if (Required("Smtp:Endpoint") is { } endpoint
            && !(Uri.TryCreate(endpoint, UriKind.Absolute, out var smtp) && smtp.Host.Length > 0 && smtp.Port > 0))
            Add("Smtp:Endpoint muss die Form tcp://host:port haben.");
        if (Required("Smtp:From") is { } from && !App.Domain.Accounts.EmailAddress.TryCreate(from, out _))
            Add("Smtp:From muss eine E-Mail-Adresse sein.");
        if (configuration["Smtp:Security"] is not (null or "" or "StartTls" or "Tls"))
            Add("Smtp:Security muss StartTls oder Tls sein.");
        if (string.IsNullOrEmpty(configuration["Smtp:User"]) != string.IsNullOrEmpty(configuration["Smtp:Password"]))
            Add("Smtp:User und Smtp:Password müssen gemeinsam angegeben werden.");

        if (Required("Proxy:Address") is { } proxy && !IPAddress.TryParse(proxy, out _))
            Add("Proxy:Address muss die IP-Adresse des Eingangs sein.");

        if (problems.Count > 0)
            throw new InvalidOperationException("Einstellungen unvollständig oder unzulässig: " + string.Join(" ", problems));

        bool Add(string problem) { problems.Add(problem); return false; }

        // Die Prüfung liegt in Infrastructure; ihre Meldung nennt nur die Einstellung.
        void Check(Action read)
        {
            try { read(); }
            catch (InvalidOperationException e) { Add(e.Message); }
        }
    }

    // Eine übergeordnete Domain braucht mindestens zwei Teile; eine bloße Endung nimmt kein Browser an.
    private static bool Covers(string domain, string host) =>
        string.Equals(domain, host, StringComparison.OrdinalIgnoreCase)
        || (domain.Contains('.') && host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
}
