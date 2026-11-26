namespace App.Api.Security;

/// <summary>Einstellungen, ohne die die Anwendung außerhalb der Entwicklung nicht starten darf.</summary>
public static class ProductionSettings
{
    public static void Ensure(IConfiguration configuration)
    {
        // Mit "*" nähme die Anwendung jeden Host-Header an.
        var hosts = configuration["AllowedHosts"]?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts is not { Length: > 0 } || hosts.Contains("*"))
            throw new InvalidOperationException("AllowedHosts muss außerhalb von Development die Hostnamen nennen, ohne *.");
        // Ohne dauerhaften, gemeinsamen Speicher wären 2FA-Schlüssel und Sitzungen nach einem Neustart verloren.
        if (string.IsNullOrWhiteSpace(configuration["DataProtection:KeysPath"]))
            throw new InvalidOperationException("DataProtection:KeysPath ist außerhalb von Development erforderlich.");
    }
}
