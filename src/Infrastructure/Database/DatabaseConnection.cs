using Npgsql;

namespace App.Infrastructure.Database;

public static class DatabaseConnection
{
    private const string Required =
        "ConnectionStrings:appdb muss SSL Mode=VerifyFull und Root Certificate=<Datei der Zertifizierungsstelle> enthalten.";

    /// <summary>Außerhalb der Entwicklung nur verschlüsselt, mit Prüfung von Zertifikat und Namen. Nie Werte ausgeben.</summary>
    public static string? Problem(string? connectionString)
    {
        try
        {
            var settings = new NpgsqlConnectionStringBuilder(connectionString);
            return settings.SslMode == SslMode.VerifyFull && !string.IsNullOrWhiteSpace(settings.RootCertificate)
                ? null : Required;
        }
        catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
        {
            return Required;
        }
    }
}
