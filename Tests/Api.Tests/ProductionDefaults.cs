using Microsoft.AspNetCore.Hosting;

namespace App.Api.Tests;

/// <summary>Vollständige Einstellungen für Tests, die die API wie im Betrieb starten. Alle Werte sind erfunden.</summary>
internal static class ProductionDefaults
{
    public static Dictionary<string, string?> Settings() => new()
    {
        ["App:PublicUrl"] = "https://app.intern.example", ["Passkeys:ServerDomain"] = "app.intern.example",
        ["AllowedHosts"] = "app.intern.example", ["ConnectionStrings:appdb"] = "Host=db;Password=sehr-geheim",
        ["Smtp:Endpoint"] = "tcp://mail.intern.example:587", ["Smtp:From"] = "app@intern.example",
        ["DataProtection:KeysPath"] = Path.Combine(Path.GetTempPath(), "app-tests-keys"),
        ["Proxy:Address"] = "172.30.0.10",
    };

    public static IWebHostBuilder UseProductionSettings(this IWebHostBuilder builder, string? without = null)
    {
        builder.UseEnvironment("Production");
        foreach (var (key, value) in Settings())
            if (key != without) builder.UseSetting(key, value);
        return builder;
    }
}
