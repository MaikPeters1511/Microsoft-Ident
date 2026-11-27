# Härtung des Zielbetriebs – Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Der Zielbetrieb verschlüsselt seine Schlüssel und die Datenbankverbindung, trennt die Datenbankrechte, schränkt die Container ein und liefert die Oberfläche mit strengen Sicherheitsheadern aus.

**Architecture:** Neue Prüfungen liegen in Infrastructure (Zertifikate, Verbindungszeichenfolge, Datenbankrechte) und werden von Api beim Start und im Befehl `migrate` aufgerufen. Alles Weitere sind Betriebsdateien in `deploy/`. Domain, Application und fachliche Endpoints bleiben unverändert.

**Tech Stack:** .NET 11, ASP.NET Core Data Protection, Npgsql, PostgreSQL 18.6, nginx 1.30 (`sub_filter`, `map`), Docker Compose, TUnit, Playwright mit installiertem Google Chrome.

**Spec:** `UserStories/archive/2026-11-27-production-hardening.openspec.md` (Annahmen mit der Zustimmung zum Plan bestätigt).

## Beim Planen erprobt (2026-11-27, Wegwerf-Versuche im Scratchpad)
| Frage | Ergebnis |
|---|---|
| Data Protection mit PEM-Zertifikat unter Linux (Image `aspnet:11.0`) | Schlüssel liegt als `EncryptedData` vor, kein `masterKey` im Klartext. Wechsel mit `UnprotectKeysWithAnyCertificate` gelingt. Abgelaufene Zertifikate lesen und schützen weiter. Vorhandene unverschlüsselte Schlüssel bleiben lesbar. |
| Unpassendes Zertifikat | Alte Daten: `CryptographicException`. Neues Schützen **gelingt trotzdem**; im Versuch lagen danach 2 statt 1 Schlüsseldateien vor, die zweite entstand vermutlich stillschweigend beim Zugriff mit dem falschen Zertifikat. `GetAllKeys()` mit Zugriff auf `Descriptor` wirft. Deshalb die eigene Startprüfung. |
| PostgreSQL-Schlüssel als eingebundene Datei (0644) | Start scheitert („has group or world access“). Kopie mit 0600 nach `/tmp` funktioniert. |
| PostgreSQL als Benutzer `postgres`, nur lesbar, `cap_drop ALL`, `no-new-privileges` | startet auf neuem und vorhandenem Volume |
| TLS | `verify-full` gelingt; ohne TLS „no pg_hba.conf entry … no encryption“ |
| Rechte | Anfügen mit `RETURNING` gelingt; Ändern, Löschen, `TRUNCATE`, `FOR UPDATE` auf `AdminAudit`, Tabellen anlegen/ändern/löschen, temporäre Tabellen und `CREATE ROLE` werden abgelehnt; `FOR UPDATE` auf andere Tabellen und `pg_advisory_xact_lock` gehen |
| CSP in Chrome, Build ohne `inlineCritical` | mit Nonce 0 Verstöße auf Anmelden, Registrieren, Passwort vergessen, Nordlicht läuft; ohne Nonce 1 Verstoß (`style-src-elem`). **Seiten nach der Anmeldung nicht erprobt.** |
| `--ignore-certificate-errors-spki-list` | virtueller Passkey lässt sich anlegen; ohne den Schalter `ERR_CERT_AUTHORITY_INVALID` |
| API, `migrate`, Eingang eingeschränkt | alle 13 Betriebstests grün (nur lesbar, `cap_drop ALL`, `no-new-privileges`, `tmpfs`, Grenzen) |
| nginx-Image | enthält `http_sub_module` |

## Downloads
Keine neuen Pakete oder Images. `Microsoft.Playwright` liegt im NuGet-Cache; der Browser ist das installierte Chrome. Muss Docker ein für Etappe 1 genehmigtes Image (**derselbe Digest**) erneut laden, ist das mit der Freigabe der Ausführung erlaubt (beim Planen geschah das mit `aspnet:11.0`, ca. 108 MB). Wäre etwas anderes nötig, **anhalten und fragen**.

## Global Constraints
- Branch `feature/account-authentication`; **nicht pushen, nicht mergen, nichts deployen.** Conventional Commits mit `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Commit nur nach grünem Lauf (`&&`).
- Test vor Implementierung, jeden neuen Test zuerst rot sehen. Alle Tests in `Tests/`.
- **Keine Geheimnisse** in Repository, Images, Logs oder Ausgaben. Testschlüssel und -passwörter entstehen zur Laufzeit.
- Die Zertifikatsprüfung wird nirgends abgeschaltet. Der Browsertest vertraut **nur** dem öffentlichen Schlüssel des Testzertifikats.
- Die Content-Security-Policy enthält nie `unsafe-inline` oder `unsafe-eval`. Braucht etwas eine Lockerung, **anhalten und fragen**. Dasselbe gilt für jede zusätzliche Linux Capability und jeden Dienst als Root.
- `app-postgres-data` enthält ein echtes lokales Konto: **nicht anfassen**. Betriebstests nur in Projekten `app-prod-test*`. Kein `docker system prune`, kein `docker volume prune`.
- Die Entwicklung mit Aspire bleibt unverändert. Vor Testläufen `aspire stop --non-interactive`.
- `SpecCoverageTests` ist seit der neuen Spec rot und wird erst in Task 7 grün; bis dahin kein Commit.

## Dateien
| Datei | Aufgabe |
|---|---|
| `src/Infrastructure/Security/KeyEncryption.cs` (neu) | Zertifikate aus der Konfiguration lesen |
| `src/Infrastructure/Security/KeyRingCheck.cs` (neu) | Start abbrechen, wenn vorhandene Schlüssel nicht lesbar sind |
| `src/Infrastructure/Database/DatabaseConnection.cs` (neu) | Verbindungszeichenfolge prüfen |
| `src/Infrastructure/Database/ApiRoleGrants.cs` (neu) | Rechte der API nach den Migrationen |
| `src/Api/Security/ProductionSettings.cs`, `src/Api/Operations/Commands.cs`, `src/Api/Program.cs` | Prüfungen aufrufen |
| `deploy/compose.yaml`, `deploy/.env.example` | Konten, Secrets, TLS, Einschränkungen |
| `deploy/db/{entrypoint.sh,pg_hba.conf,init/10-roles.sh}` (neu) | Datenbankstart, Zugriffsregeln, Konten |
| `deploy/nginx.conf.template`, `src/web/angular.json` | Header, Nonce, Build ohne Inline-Skript |
| `Tests/Deployment/{Stack.cs,AdminAccount.cs,DatabaseTests.cs,HardeningTests.cs,HeaderTests.cs,BrowserTests.cs}` | Betriebstests |

---

### Task 1: Data-Protection-Schlüssel verschlüsseln

**Files:** Create: `src/Infrastructure/Security/{KeyEncryption,KeyRingCheck}.cs`, `Tests/Infrastructure.Tests/KeyEncryptionTests.cs`, `Tests/Api.Tests/KeyRingTests.cs`; Modify: `src/Infrastructure/DependencyInjection.cs`, `src/Api/Security/ProductionSettings.cs`, `src/Api/Program.cs`, `Tests/Api.Tests/{ProductionDefaults,ProductionSettingsTests}.cs`

**Interfaces – Produces:** `KeyEncryption.CertificateSetting = "DataProtection:Certificate"`, `.KeySetting = "DataProtection:CertificateKey"`, `.PreviousSetting = "DataProtection:PreviousCertificates"`; `X509Certificate2? KeyEncryption.Current(IConfiguration)`; `X509Certificate2[] KeyEncryption.Previous(IConfiguration)`; beide werfen `InvalidOperationException`, deren Meldung die Einstellung ohne Inhalte nennt. `ProductionDefaults.NewCertificate(string name, int fromDays = -1, int toDays = 30)` → `(string Certificate, string Key)` (PEM).

- [ ] **Step 1: Testwerte.** In `ProductionDefaults` ergänzen. Ablage und Zertifikat gelten je Testprozess; ein gemeinsamer Ordner mit Schlüsseln früherer Läufe ließe die neue Startprüfung scheitern.

```csharp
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
```
In `Settings()`: `["DataProtection:KeysPath"] = KeysPath`, `["DataProtection:Certificate"] = KeyCertificate.Certificate`, `["DataProtection:CertificateKey"] = KeyCertificate.Key`.

- [ ] **Step 2: Rote Tests.** `KeyEncryptionTests`:

```csharp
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
```

`KeyRingTests` (Api.Tests):

```csharp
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
```

In `ProductionSettingsTests.MissingSettings_StopTheStart` ergänzen: `[Arguments("DataProtection:Certificate", null)]`, `[Arguments("DataProtection:CertificateKey", null)]`, `[Arguments("DataProtection:Certificate", "sehr-geheim-aber-kein-zertifikat")]`, `[Arguments("DataProtection:PreviousCertificates", "sehr-geheim-aber-kein-zertifikat")]`.

- [ ] **Step 3:** `dotnet test --project Tests/Infrastructure.Tests` und `--project Tests/Api.Tests` → rot.
- [ ] **Step 4: `KeyEncryption.cs`**

```csharp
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
```

- [ ] **Step 5: `KeyRingCheck.cs`**

```csharp
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure.Security;

/// <summary>
/// Data Protection legt bei nicht lesbaren Schlüsseln stillschweigend neue an; 2FA-Schlüssel wären dann verloren.
/// Deshalb vor allen anderen Diensten jeden vorhandenen Schlüssel lesen.
/// </summary>
public sealed class KeyRingCheck(IKeyManager keys) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var key in keys.GetAllKeys()) _ = key.Descriptor;
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException($"{KeyEncryption.CertificateSetting} passt nicht zu den vorhandenen "
                + $"Schlüsseln. Frühere Zertifikate gehören in {KeyEncryption.PreviousSetting}.");
        }
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

- [ ] **Step 6: Verdrahten.** In `AddInfrastructure` nach `PersistKeysToFileSystem`:

```csharp
if (KeyEncryption.Current(builder.Configuration) is { } certificate)
{
    dataProtection.ProtectKeysWithCertificate(certificate)
        .UnprotectKeysWithAnyCertificate([certificate, .. KeyEncryption.Previous(builder.Configuration)]);
    builder.Services.AddHostedService<KeyRingCheck>();
}
```
`ProductionSettings.Ensure` nach `Required("DataProtection:KeysPath")`:

```csharp
var hasCertificate = Required(KeyEncryption.CertificateSetting) is not null;
if (Required(KeyEncryption.KeySetting) is not null && hasCertificate)
    Check(() => KeyEncryption.Current(configuration));
Check(() => KeyEncryption.Previous(configuration));
```
mit der lokalen Funktion `void Check(Action read) { try { read(); } catch (InvalidOperationException e) { Add(e.Message); } }` (bei `Func`-Rückgaben `() => _ = …`). In `Program.cs` ist nichts weiter nötig.

- [ ] **Step 7:** beide Testprojekte grün. **Gegenprobe:** `AddHostedService<KeyRingCheck>()` auskommentieren → `WrongCertificate_…` rot; wiederherstellen. Bleibt er ohne die Prüfung grün oder wirft die Prüfung nicht vor dem Anlegen neuer Schlüssel, anhalten und die Ursache untersuchen.

### Task 2: Nur geprüfte Datenbankverbindungen

**Files:** Create: `src/Infrastructure/Database/DatabaseConnection.cs`; Modify: `ProductionSettings.cs`, `Commands.cs`, `Program.cs`, `Tests/Api.Tests/{ProductionDefaults,ProductionSettingsTests,OperationsTests}.cs`

**Interfaces – Produces:** `string? DatabaseConnection.Problem(string? connectionString)` (Meldung ohne Werte oder `null`); `Commands.MigrateAsync(IConfiguration configuration, TextWriter? output = null, bool production = false)`.

- [ ] **Step 1: Rote Tests.** In `ProductionDefaults` und `OperationsTests.Unreachable` an die Zeichenfolge anhängen: `;SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt`. Neu:

```csharp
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
```
In `OperationsTests`:

```csharp
[Test]
public async Task Migration_InProduction_RefusesAnUnverifiedConnection()
{
    var output = new StringWriter();

    var code = await Commands.MigrateAsync(Settings(
        ("ConnectionStrings:appdb", "Host=db;Password=sehr-geheim"), ("Database:ApiRole", "app_api")),
        output, production: true);

    await Assert.That(code).IsEqualTo(1);
    await Assert.That(output.ToString()).Contains("ConnectionStrings:appdb").And.DoesNotContain("sehr-geheim");
}
```
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3: Implementierung.**

```csharp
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
```
`ProductionSettings`: `if (Required("ConnectionStrings:appdb") is { } connection && DatabaseConnection.Problem(connection) is { } problem) Add(problem);`
`MigrateAsync` zu Beginn:

```csharp
if (production && DatabaseConnection.Problem(configuration.GetConnectionString("appdb")) is { } problem)
{
    await output.WriteLineAsync($"Schema konnte nicht aktualisiert werden: {problem}");
    return 1;
}
```
`Program.cs`: `Commands.MigrateAsync(settings, production: Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "Development")`.
- [ ] **Step 4:** `Tests/Api.Tests` grün.

### Task 3: Rechte der API nach dem Schemaschritt

**Files:** Create: `src/Infrastructure/Database/ApiRoleGrants.cs`; Modify: `Commands.cs`, `Tests/Api.Tests/OperationsTests.cs`

**Interfaces – Produces:** `bool ApiRoleGrants.IsValidName(string?)`, `Task ApiRoleGrants.ApplyAsync(AppDbContext, string role)`; Einstellung `Database:ApiRole` (in Produktion Pflicht für `migrate`).

- [ ] **Step 1: Roter Test** (die Wirkung prüft Task 4 gegen eine echte Datenbank):

```csharp
[Test]
[Arguments(null)]
[Arguments("App_Api")]
[Arguments("app_api; drop table x")]
[Arguments("\"app\"")]
public async Task Migration_InProduction_NeedsAValidApiRole(string? role)
{
    var output = new StringWriter();
    var values = new List<(string, string)> { ("ConnectionStrings:appdb", Unreachable) };
    if (role is not null) values.Add(("Database:ApiRole", role));

    var code = await Commands.MigrateAsync(Settings([.. values]), output, production: true);

    await Assert.That(code).IsEqualTo(1);
    await Assert.That(output.ToString()).Contains("Database:ApiRole");
}
```
- [ ] **Step 2: Implementierung.**

```csharp
using System.Text.RegularExpressions;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Database;

public static partial class ApiRoleGrants
{
    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex Name();

    public static bool IsValidName(string? role) => role is not null && Name().IsMatch(role);

    /// <summary>
    /// Nach jedem Schemaschritt, damit neue Tabellen erfasst sind. In einer Transaktion: Die laufende API darf das
    /// Admin-Protokoll nie auch nur kurz ändern können. Bewusst ohne Standardrechte für künftige Tabellen.
    /// </summary>
    public static async Task ApplyAsync(AppDbContext database, string role)
    {
        // Bezeichner lassen sich nicht als Parameter übergeben; deshalb die strenge Namensregel.
        if (!IsValidName(role)) throw new InvalidOperationException("Database:ApiRole ist kein zulässiger Name.");
        await using var transaction = await database.Database.BeginTransactionAsync();
        foreach (var statement in new[]
        {
            $"GRANT USAGE ON SCHEMA public TO {role}",
            $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}",
            $"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {role}",
            $"REVOKE UPDATE, DELETE ON \"AdminAudit\" FROM {role}",
            $"REVOKE ALL ON \"__EFMigrationsHistory\" FROM {role}",
        })
            await database.Database.ExecuteSqlRawAsync(statement);
        await transaction.CommitAsync();
    }
}
```
In `MigrateAsync`: nach der Verbindungsprüfung `var role = configuration["Database:ApiRole"];` und `if ((production || role is not null) && !ApiRoleGrants.IsValidName(role)) { …"Database:ApiRole fehlt oder ist kein zulässiger Name."; return 1; }`; nach `MigrateAsync()` des Kontexts `if (role is not null) await ApiRoleGrants.ApplyAsync(database, role);`.
- [ ] **Step 3:** `Tests/Api.Tests` grün.

### Task 4: Getrennte Konten und TLS in der Zusammenstellung

**Files:** Create: `deploy/db/{entrypoint.sh,pg_hba.conf,init/10-roles.sh}`, `Tests/Deployment/{AdminAccount,DatabaseTests,HardeningTests}.cs`; Modify: `deploy/compose.yaml`, `deploy/.env.example`, `Tests/Deployment/{Stack,StackTests,Mailpit}.cs`

- [ ] **Step 1: `Stack` erweitern.**
  - `ConnectionString(string user, string password)` → `$"Host=db;Database=appdb;Username={user};Password={password};SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt"`.
  - Eigenschaften `OwnerPassword`, `ApiPassword` (wie `DatabasePassword` zufällig), `WebCertificate` (PEM), `KeyCertificate` (`(string Certificate, string Key)`).
  - Neue Dateien unter `secrets/`: `db_owner_password`, `db_api_password`, `ConnectionStrings__appdb` (`app_api`), `ConnectionStrings__migrate` (`app_owner`), `db.crt`/`db.key` (`Authority.Issue("db")`), `db-ca.crt`, `DataProtection__Certificate`, `DataProtection__CertificateKey`, `DataProtection__PreviousCertificates` (leer).
  - `public static (string Certificate, string Key) NewKeyCertificate()` (selbstsigniert, RSA 2048, 30 Tage; Code wie `ProductionDefaults.NewCertificate`).
  - `FailedSchemaStep_KeepsTheApiStopped` schreibt das falsche Passwort nach `secrets/ConnectionStrings__migrate` (Konto `app_owner`) und prüft zusätzlich, dass Ausgaben `OwnerPassword` und `ApiPassword` nicht enthalten.
  - `Mailpit.LinkAsync(string address, string path)`: wartet bis 30 s auf eine Nachricht, deren Text `{path}?accountId=…&token=…` enthält, und liefert beide Werte; `ConfirmationAsync` ruft sie mit `/confirm-email` auf.
- [ ] **Step 2: `AdminAccount.cs`.** Genau ein erster Administrator je Lauf, für Datenbank- und Browsertests.

```csharp
using App.Specs.Support;

namespace App.Deployment.Tests;

/// <summary>Der erste Administrator der gemeinsamen Zusammenstellung, mit 2FA als zweitem Faktor.</summary>
public sealed class AdminAccount
{
    public const string Address = "admin-test@example.test";
    private static readonly Lazy<Task<AdminAccount>> Shared = new(CreateAsync);
    public static Task<AdminAccount> GetAsync() => Shared.Value;

    private readonly string _key;
    private long _used;

    private AdminAccount(string key, long used) => (_key, _used) = (key, used);

    /// <summary>Jeder Code gilt nur einmal; die Anwendung nimmt höchstens das nächste Zeitfenster an.</summary>
    public async Task<string> NextCodeAsync()
    {
        var next = Math.Max(_used + 1, Totp.Window());
        while (next > Totp.Window() + 1) await Task.Delay(1000);
        _used = next;
        return Totp.CodeAt(_key, next);
    }

    public async Task<Visitor> SignInAsync(Stack stack)
    {
        var visitor = new Visitor(stack);
        (await visitor.SignInAsync(Address)).EnsureSuccessStatusCode();
        (await visitor.PostAsync("/api/auth/login/two-factor", new { code = await NextCodeAsync() }))
            .EnsureSuccessStatusCode();
        return visitor;
    }

    private static async Task<AdminAccount> CreateAsync()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        await visitor.CreateAccountAsync(Address);
        (await visitor.SignInAsync(Address)).EnsureSuccessStatusCode();
        var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        var used = Totp.Window();
        (await visitor.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(key, used) }))
            .EnsureSuccessStatusCode();
        // Die Rolle entsteht nur beim Start.
        await stack.RecreateApiAsync(new Dictionary<string, string> { ["ADMIN_INITIAL_EMAIL"] = Address });
        await stack.RecreateApiAsync();
        return new(key, used);
    }
}
```
- [ ] **Step 3: Rote Tests.** `DatabaseTests.cs`:

```csharp
using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class DatabaseTests
{
    /// <summary>SQL über das Netz mit TLS, mit den Zugangsdaten eines Kontos der Zusammenstellung.</summary>
    private static Task<CommandResult> SqlAsync(Stack stack, string user, string password, string sql, string ssl = "require") =>
        stack.ComposeAsync(["exec", "-T", "-e", $"PGPASSWORD={password}", "db", "psql",
            $"host=db dbname=appdb user={user} sslmode={ssl}", "-v", "ON_ERROR_STOP=1", "-tAc", sql]);

    private static async Task<string> AdminSqlAsync(Stack stack, string sql) => (await stack.RequireAsync(
        "exec", "-T", "db", "psql", "-U", "postgres", "-d", "appdb", "-tAc", sql)).Trim();

    [Test]
    [Arguments("CREATE TABLE boese(a int)")]
    [Arguments("CREATE TEMP TABLE boese(a int)")]
    [Arguments("ALTER TABLE \"AspNetUsers\" ADD COLUMN boese int")]
    [Arguments("DROP TABLE \"AspNetUsers\"")]
    [Arguments("CREATE ROLE boese")]
    [Arguments("SELECT * FROM \"__EFMigrationsHistory\"")]
    public async Task ApiAccount_CannotChangeTheSchema(string sql)
    {
        var stack = await Stack.GetAsync();

        var result = await SqlAsync(stack, "app_api", stack.ApiPassword, sql);

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("ERROR:");
        await Assert.That(result.Output.Contains("permission denied") || result.Output.Contains("must be owner")).IsTrue();
    }

    [Test]
    public async Task AdminAudit_CanOnlyBeAppended()
    {
        var stack = await Stack.GetAsync();
        // Ein zweiter Schemaschritt darf die Rechte nicht wieder weiten.
        await Assert.That((await stack.ComposeAsync(["run", "--rm", "--no-deps", "-T", "migrate"])).Code).IsEqualTo(0);
        var insert = await SqlAsync(stack, "app_api", stack.ApiPassword,
            "INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('test','Test',now()) RETURNING \"Id\"");
        await Assert.That(insert.Code).IsEqualTo(0);
        var before = await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\"");

        foreach (var sql in new[] { "UPDATE \"AdminAudit\" SET \"Action\"='weg'", "DELETE FROM \"AdminAudit\"",
            "TRUNCATE \"AdminAudit\"" })
        {
            var result = await SqlAsync(stack, "app_api", stack.ApiPassword, sql);
            await Assert.That(result.Output).Contains("permission denied");
        }

        await Assert.That(await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\"")).IsEqualTo(before);
        await Assert.That(await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\" WHERE \"Action\"='weg'")).IsEqualTo("0");
    }

    [Test]
    public async Task Application_WorksWithRestrictedRights()
    {
        var stack = await Stack.GetAsync();
        var admin = await AdminAccount.GetAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);
        // Unbekannte Adresse und falsches Passwort: Zählstände.
        await Assert.That((await visitor.SignInAsync(Visitor.NewAddress())).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await visitor.PostAsync("/api/auth/login", new { email = address, password = "falsch-falsch-falsch" }))
            .StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        (await visitor.PostAsync("/api/auth/forgot-password", new { email = address })).EnsureSuccessStatusCode();
        var (accountId, token) = await stack.Mail.LinkAsync(address, "/reset-password");
        (await visitor.PostAsync("/api/auth/reset-password", new { accountId, token, password = Visitor.Password }))
            .EnsureSuccessStatusCode();
        (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
        var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
        (await visitor.PostAsync("/api/auth/two-factor/enable",
            new { code = App.Specs.Support.Totp.Code(setup.GetProperty("sharedKey").GetString()!) })).EnsureSuccessStatusCode();
        (await visitor.PostAsync("/api/auth/two-factor/disable", new { })).EnsureSuccessStatusCode();

        using var administrator = await admin.SignInAsync(stack);
        var page = await Visitor.JsonAsync(await administrator.PostAsync("/api/admin/users/search", new { search = address, page = 1 }));
        var id = page.GetProperty("items")[0].GetProperty("id").GetString();
        var before = await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\"");
        foreach (var action in new[] { "block", "unblock" })
            await Assert.That((await administrator.PostAsync($"/api/admin/users/{id}/{action}", new { })).StatusCode)
                .IsEqualTo(HttpStatusCode.NoContent);

        await Assert.That(int.Parse(await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\"")))
            .IsEqualTo(int.Parse(before) + 2);
        var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;
        await Assert.That(logs).DoesNotContain("permission denied");
    }

    [Test]
    public async Task ApiAndMigration_DoNotKnowTheAdministratorPassword()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "api", "migrate" })
        {
            var inspect = (await Docker.RunAsync(["inspect", "-f",
                "{{json .Config.Env}} {{range .Mounts}}{{.Source}} {{end}}", await stack.ContainerAsync(service)])).Output;
            await Assert.That(inspect).DoesNotContain(stack.DatabasePassword);
            await Assert.That(inspect).DoesNotContain("postgres_password");
        }
    }

    [Test]
    public async Task Connections_AreEncrypted()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        await visitor.SignInAsync(Visitor.NewAddress()); // mindestens eine Verbindung

        var state = await AdminSqlAsync(stack, "SELECT count(*) FILTER (WHERE s.ssl) || '/' || count(*) "
            + "FROM pg_stat_activity a JOIN pg_stat_ssl s USING (pid) WHERE a.usename = 'app_api'");

        var parts = state.Split('/');
        await Assert.That(int.Parse(parts[1])).IsGreaterThan(0);
        await Assert.That(parts[0]).IsEqualTo(parts[1]);
    }

    [Test]
    public async Task PlainConnection_IsRejected()
    {
        var stack = await Stack.GetAsync();
        foreach (var (user, password) in new[] { ("app_api", stack.ApiPassword), ("app_owner", stack.OwnerPassword),
            ("postgres", stack.DatabasePassword) })
        {
            var result = await SqlAsync(stack, user, password, "SELECT 1", ssl: "disable");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("no encryption");
        }
    }

    [Test]
    public async Task ForeignDatabaseCertificate_KeepsTheApiStopped()
    {
        await Stack.GetAsync();
        var stack = Stack.Separate("tls", "172.31.197");
        using var foreign = new TestAuthority();
        var certificate = foreign.Issue("db");
        stack.Write("secrets/db.crt", certificate.Certificate);
        stack.Write("secrets/db.key", certificate.Key);
        try
        {
            await stack.DownAsync();

            var up = await stack.ComposeAsync(["up", "-d", "--wait", "api"]);

            await Assert.That(up.Code).IsNotEqualTo(0);
            var state = (await Docker.RunAsync(["inspect", "-f", "{{.State.Status}}",
                await stack.ContainerAsync("api")])).Output.Trim();
            await Assert.That(state).IsEqualTo("created");
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "migrate"])).Output;
            await Assert.That(logs).Contains("Schema konnte nicht aktualisiert werden");
            await Assert.That(logs).DoesNotContain(stack.OwnerPassword);
        }
        finally { await stack.DisposeAsync(); }
    }
}
```
`HardeningTests.cs`:

```csharp
using System.Net;
using App.Specs.Support;

namespace App.Deployment.Tests;

[NotInParallel]
public class HardeningTests
{
    private const string KeyFiles = "cat /var/lib/app/keys/*.xml";

    [Test]
    public async Task StoredKeys_AreEncrypted()
    {
        var stack = await Stack.GetAsync();

        var keys = await stack.RequireAsync("exec", "-T", "api", "sh", "-c", KeyFiles);

        await Assert.That(keys).Contains("EncryptedData");
        await Assert.That(keys).DoesNotContain("<masterKey").And.DoesNotContain("unencrypted form");
    }

    [Test]
    public async Task ChangedCertificate_KeepsTwoFactorUsable()
    {
        var stack = await Stack.GetAsync();
        var address = Visitor.NewAddress();
        string key;
        long used;
        using (var visitor = new Visitor(stack))
        {
            await visitor.CreateAccountAsync(address);
            (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
            var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
            key = setup.GetProperty("sharedKey").GetString()!;
            used = Totp.Window();
            (await visitor.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(key, used) }))
                .EnsureSuccessStatusCode();
        }

        // Dauerhaft gewechselt: Die folgenden Tests laufen mit dem neuen und dem früheren Zertifikat.
        stack.ChangeKeyCertificate(Stack.NewKeyCertificate());
        await stack.UpAsync("--force-recreate");

        using var later = new Visitor(stack);
        var first = await Visitor.JsonAsync(await later.SignInAsync(address));
        await Assert.That(first.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        var next = Math.Max(used + 1, Totp.Window());
        var second = await later.PostAsync("/api/auth/login/two-factor", new { code = Totp.CodeAt(key, next) });
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task Containers_RunRestricted()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "db", "api", "migrate", "web" })
        {
            var state = (await Docker.RunAsync(["inspect", "-f",
                "{{.HostConfig.ReadonlyRootfs}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.CapAdd}}|"
                + "{{json .HostConfig.SecurityOpt}}|{{.HostConfig.Privileged}}|{{.HostConfig.Memory}}|{{.HostConfig.PidsLimit}}",
                await stack.ContainerAsync(service)])).Output.Trim().Split('|');
            await Assert.That(state[0]).IsEqualTo("true");
            await Assert.That(state[1]).IsEqualTo("[\"ALL\"]");
            await Assert.That(state[2]).IsEqualTo("null");
            await Assert.That(state[3]).Contains("no-new-privileges:true");
            await Assert.That(state[4]).IsEqualTo("false");
            await Assert.That(long.Parse(state[5])).IsGreaterThan(0);
            await Assert.That(long.Parse(state[6])).IsGreaterThan(0);
        }
        foreach (var (service, target) in new[] { ("db", "/usr/lib/test"), ("api", "/app/Api.dll"), ("web", "/usr/share/nginx/html/index.html") })
        {
            // Kein Prozess läuft als Root; geprüft am laufenden Dienst, nicht an der Einstellung.
            var lines = await stack.RequireAsync("exec", "-T", service, "sh", "-c",
                "grep -h '^Uid:' /proc/[0-9]*/status 2>/dev/null; true");
            var users = lines.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[1].Trim()).ToList();
            await Assert.That(users).IsNotEmpty();
            await Assert.That(users).DoesNotContain("0");
            var write = await stack.ComposeAsync(["exec", "-T", service, "sh", "-c", $"touch {target}"]);
            await Assert.That(write.Code).IsNotEqualTo(0);
        }
    }
}
```
`Stack.ChangeKeyCertificate(next)`: hängt das bisherige Paar an `DataProtection__PreviousCertificates` an, schreibt `next` als aktuelles Paar und setzt `KeyCertificate`.
Zusätzlich in `HardeningTests` die Prüfung ohne passendes Zertifikat im Betrieb (ergänzt `KeyRingTests`):

```csharp
[Test]
public async Task MissingCertificate_StopsTheApi_WithoutNewKeys()
{
    var stack = await Stack.GetAsync();
    Task<string> CountAsync() => stack.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "api",
        "-c", "ls /var/lib/app/keys | wc -l");
    var before = (await CountAsync()).Trim().Split('\n')[^1];
    var restore = stack.SnapshotKeyCertificates();
    try
    {
        var other = Stack.NewKeyCertificate();
        stack.Write("secrets/DataProtection__Certificate", other.Certificate);
        stack.Write("secrets/DataProtection__CertificateKey", other.Key);
        stack.Write("secrets/DataProtection__PreviousCertificates", "");

        var result = await stack.ComposeAsync(["up", "-d", "--wait", "--force-recreate", "--no-deps", "api"]);

        await Assert.That(result.Code).IsNotEqualTo(0);
        var logs = (await stack.ComposeAsync(["logs", "--no-color", "api"])).Output;
        await Assert.That(logs).Contains("DataProtection:Certificate passt nicht");
        await Assert.That(logs).DoesNotContain("PRIVATE KEY");
        await Assert.That((await CountAsync()).Trim().Split('\n')[^1]).IsEqualTo(before);
    }
    finally
    {
        restore();
        await stack.RecreateApiAsync();
    }
}
```
`Stack.SnapshotKeyCertificates()` liest die drei Dateien und liefert eine `Action`, die sie zurückschreibt.
- [ ] **Step 4:** `dotnet test --project Tests/Deployment` → die neuen Tests rot, weil Konten, TLS und Einschränkungen fehlen.
- [ ] **Step 5: `deploy/db/entrypoint.sh`** (ausführbar):

```bash
#!/usr/bin/env bash
set -euo pipefail
# PostgreSQL verlangt, dass nur sein Benutzer den Schlüssel lesen kann. Die bereitgestellte Datei erfüllt das nicht.
install -m 0600 /run/secrets/db.key /tmp/db.key
exec docker-entrypoint.sh postgres \
  -c ssl=on -c ssl_min_protocol_version=TLSv1.2 \
  -c ssl_cert_file=/run/secrets/db.crt -c ssl_key_file=/tmp/db.key \
  -c hba_file=/etc/app/pg_hba.conf
```
`deploy/db/pg_hba.conf`:

```
# Lokal im Container (Einrichtung und Notfallweg). Über das Netz nur verschlüsselt, mit Passwort.
local   all all                trust
hostssl all all 0.0.0.0/0      scram-sha-256
hostssl all all ::0/0          scram-sha-256
```
`deploy/db/init/10-roles.sh` (ausführbar; läuft nur beim ersten Start einer leeren Datenbank):

```bash
#!/usr/bin/env bash
set -euo pipefail
psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  -v owner="$(cat /run/secrets/db_owner_password)" -v api="$(cat /run/secrets/db_api_password)" <<'SQL'
CREATE ROLE app_owner LOGIN PASSWORD :'owner';
CREATE ROLE app_api LOGIN PASSWORD :'api';
REVOKE ALL ON DATABASE appdb FROM PUBLIC;
GRANT CONNECT ON DATABASE appdb TO app_owner, app_api;
ALTER SCHEMA public OWNER TO app_owner;
GRANT USAGE ON SCHEMA public TO app_api;
SQL
```
- [ ] **Step 6: `deploy/compose.yaml`.** Anker und Dienste so ändern (Rest unverändert):

```yaml
x-restricted: &restricted
  read_only: true
  cap_drop: [ALL]
  security_opt: ["no-new-privileges:true"]

x-api: &api
  <<: *restricted
  image: app-api
  build: { context: .., dockerfile: deploy/api.Dockerfile }
  tmpfs: [/tmp]
  mem_limit: ${API_MEMORY:-768m}
  pids_limit: ${API_PIDS:-300}
  environment: &api-environment
    # wie bisher
  volumes:
    - ${CA_DIR:-./no-ca}:/run/ca:ro

services:
  db:
    <<: *restricted
    image: postgres:18.6@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42
    restart: unless-stopped
    user: postgres
    entrypoint: [bash, /etc/app/entrypoint.sh]
    tmpfs: ["/tmp", "/var/run/postgresql:mode=1777"]
    mem_limit: ${DB_MEMORY:-1g}
    pids_limit: ${DB_PIDS:-200}
    environment: { POSTGRES_DB: appdb, POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password }
    secrets: [postgres_password, db_owner_password, db_api_password, db.crt, db.key]
    volumes:
      - db:/var/lib/postgresql
      - ./db/entrypoint.sh:/etc/app/entrypoint.sh:ro
      - ./db/pg_hba.conf:/etc/app/pg_hba.conf:ro
      - ./db/init:/docker-entrypoint-initdb.d:ro
    networks: [data]
    # Über TCP: Während der Ersteinrichtung nimmt die Datenbank nur lokale Verbindungen an und ist nicht bereit.
    healthcheck: { test: [CMD, pg_isready, -h, 127.0.0.1, -U, postgres, -d, appdb], interval: 3s, retries: 20 }

  migrate:
    <<: *api
    command: [migrate]
    restart: "no"
    networks: [data]
    environment:
      <<: *api-environment
      Database__ApiRole: app_api
    secrets:
      - { source: ConnectionStrings__migrate, target: ConnectionStrings__appdb }
      - db-ca.crt
    depends_on: { db: { condition: service_healthy } }

  api:
    <<: *api
    secrets: [ConnectionStrings__appdb, db-ca.crt, Smtp__Password, DataProtection__Certificate,
      DataProtection__CertificateKey, DataProtection__PreviousCertificates]
    # restart, volumes, networks, depends_on, healthcheck wie bisher

  web:
    <<: *restricted
    tmpfs: ["/tmp", "/etc/nginx/conf.d:mode=1777"]
    mem_limit: ${WEB_MEMORY:-128m}
    pids_limit: ${WEB_PIDS:-100}
    # Rest wie bisher

secrets:
  db_owner_password: { file: "${SECRETS_DIR}/db_owner_password" }
  db_api_password: { file: "${SECRETS_DIR}/db_api_password" }
  ConnectionStrings__migrate: { file: "${SECRETS_DIR}/ConnectionStrings__migrate" }
  db.crt: { file: "${SECRETS_DIR}/db.crt" }
  db.key: { file: "${SECRETS_DIR}/db.key" }
  db-ca.crt: { file: "${SECRETS_DIR}/db-ca.crt" }
  DataProtection__Certificate: { file: "${SECRETS_DIR}/DataProtection__Certificate" }
  DataProtection__CertificateKey: { file: "${SECRETS_DIR}/DataProtection__CertificateKey" }
  DataProtection__PreviousCertificates: { file: "${SECRETS_DIR}/DataProtection__PreviousCertificates" }
```
Das `secrets:` im Anker `x-api` entfällt. `.env.example`: Dateiliste auf 14 Dateien mit Zweck, beide Verbindungszeichenfolgen als Muster, Hinweise „Zertifikat für die Schlüssel sichern; frühere Paare dauerhaft in `DataProtection__PreviousCertificates` behalten“, `db.crt` mit Namen `db`, optionale Grenzen (`API_MEMORY` usw.).
- [ ] **Step 7:** `dotnet test --project Tests/Deployment` grün. **Gegenproben,** je einzeln, danach mit `cmp` wiederherstellen:
  (a) `REVOKE UPDATE, DELETE ON "AdminAudit"` aus `ApiRoleGrants` entfernen → `AdminAudit_CanOnlyBeAppended` rot.
  (b) `ConnectionStrings__appdb` in `Stack` auf Konto `postgres` stellen → `ApiAccount_CannotChangeTheSchema` rot.
  (c) in `pg_hba.conf` `hostssl` durch `host` ersetzen → `PlainConnection_IsRejected` rot.
  (d) `read_only` aus `x-restricted` entfernen → `Containers_RunRestricted` rot.
  (e) `ProtectKeysWithCertificate` in `DependencyInjection` entfernen → `StoredKeys_AreEncrypted` rot.
  (f) `DataProtection__PreviousCertificates` beim Wechsel nicht fortschreiben → `ChangedCertificate_…` rot.

### Task 5: Sicherheitsheader und Content-Security-Policy

**Files:** Create: `Tests/Deployment/HeaderTests.cs`; Modify: `deploy/nginx.conf.template`, `src/web/angular.json`

- [ ] **Step 1: Rote Tests.**

```csharp
using System.Net;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

[NotInParallel]
public partial class HeaderTests
{
    [GeneratedRegex("'nonce-([0-9a-f]{32})'")]
    private static partial Regex Nonce();

    private static string[] Values(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values)
            ? [.. values] : [];

    private static string PagePolicy(string nonce) =>
        $"default-src 'none'; script-src 'self'; style-src 'self' 'nonce-{nonce}'; img-src 'self' data:; "
        + "font-src 'self'; connect-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'";

    private static async Task AssertProtectedAsync(HttpResponseMessage response)
    {
        await Assert.That(Values(response, "Strict-Transport-Security")).IsEquivalentTo(["max-age=31536000"]);
        await Assert.That(Values(response, "X-Content-Type-Options")).IsEquivalentTo(["nosniff"]);
        await Assert.That(Values(response, "Referrer-Policy")).IsEquivalentTo(["no-referrer"]);
        await Assert.That(Values(response, "Content-Security-Policy").Length).IsEqualTo(1);
    }

    [Test]
    public async Task EveryResponse_CarriesTheProtectionOnce()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var html = await (await visitor.GetAsync("/")).Content.ReadAsStringAsync();
        var script = Regex.Match(html, "src=\"(main-[^\"]+\\.js)\"").Groups[1].Value;

        foreach (var path in new[] { "/", "/login", "/index.html", "/" + script, "/theme-init.js", "/i18n/de.json", "/fehlt.js" })
        {
            var response = await visitor.GetAsync(path);
            await AssertProtectedAsync(response);
            await Assert.That(Values(response, "Content-Security-Policy")[0]).StartsWith("default-src 'none'; script-src 'self';");
            await Assert.That(Values(response, "Content-Security-Policy")[0]).DoesNotContain("unsafe-");
        }
        foreach (var path in new[] { "/api/auth/antiforgery", "/api/auth/me" })
        {
            var response = await visitor.GetAsync(path);
            await AssertProtectedAsync(response);
            await Assert.That(Values(response, "Content-Security-Policy")[0])
                .IsEqualTo("default-src 'none'; frame-ancestors 'none'");
            await Assert.That(string.Join(",", Values(response, "Cache-Control"))).Contains("no-store");
            await Assert.That(Values(response, "Cache-Control").Length).IsEqualTo(1);
        }
        // Fehler, den der Eingang selbst erzeugt.
        var tooLarge = await visitor.PostOnceAsync("/api/auth/forgot-password", new { email = new string('a', 70_000) });
        await Assert.That(tooLarge.StatusCode).IsEqualTo(HttpStatusCode.RequestEntityTooLarge);
        await AssertProtectedAsync(tooLarge);
        var file = await visitor.GetAsync("/" + script);
        await Assert.That(string.Join(",", Values(file, "Cache-Control"))).Contains("immutable");
    }

    [Test]
    public async Task EveryPage_GetsItsOwnNonce()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var seen = new List<string>();
        foreach (var path in new[] { "/", "/", "/profile" })
        {
            var response = await visitor.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            var policy = Values(response, "Content-Security-Policy")[0];
            var nonce = Nonce().Match(policy).Groups[1].Value;
            seen.Add(nonce);
            await Assert.That(policy).IsEqualTo(PagePolicy(nonce));
            await Assert.That(body).Contains($"<app-root ngCspNonce=\"{nonce}\">");
            // Ein zwischengespeicherter Inhalt hätte eine fremde Nonce.
            await Assert.That(string.Join(",", Values(response, "Cache-Control"))).IsEqualTo("no-store");
            await Assert.That(Values(response, "ETag")).IsEmpty();
            await Assert.That(Values(response, "Last-Modified")).IsEmpty();
            await Assert.That(body).DoesNotContain("<script>").And.DoesNotContain("onload=");
        }
        await Assert.That(seen.Distinct().Count()).IsEqualTo(3);
    }
}
```
- [ ] **Step 2:** rot sehen.
- [ ] **Step 3: `src/web/angular.json`,** in `configurations.production` ergänzen:

```json
"optimization": { "scripts": true, "styles": { "minify": true, "inlineCritical": false }, "fonts": true },
```
- [ ] **Step 4: `deploy/nginx.conf.template`.** Vor den `server`-Blöcken:

```nginx
# Alle Schutzangaben stehen auf Server-Ebene: Ein add_header in einem location ersetzte sie.
# Werte je Pfad kommen deshalb aus Tabellen. Ein leerer Wert erzeugt keinen Header.
map $uri $app_policy {
  default "default-src 'none'; script-src 'self'; style-src 'self' 'nonce-$request_id'; img-src 'self' data:; font-src 'self'; connect-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'";
  ~^/api/ "default-src 'none'; frame-ancestors 'none'";
}
map $uri $app_cache {
  default "no-cache";
  /index.html "no-store";
  # Ohne Hash im Namen; darf nicht dauerhaft zwischengespeichert werden.
  /theme-init.js "no-cache";
  ~\.(js|css)$ "public, max-age=31536000, immutable";
  # Die API setzt ihre Angabe selbst.
  ~^/api/ "";
}
```
Im `server`-Block für `8443 ssl` die bisherigen `location`-Regeln für Cache-Angaben ersetzen:

```nginx
  add_header Strict-Transport-Security "max-age=31536000" always;
  add_header X-Content-Type-Options "nosniff" always;
  add_header Referrer-Policy "no-referrer" always;
  add_header Content-Security-Policy $app_policy always;
  # Ohne "always": Fehlende Dateien dürfen nicht als unveränderlich gelten.
  add_header Cache-Control $app_cache;

  # Angular gibt eingefügten Stilen diese Nonce. Sie ändert sich mit jeder Antwort.
  sub_filter '<app-root>' '<app-root ngCspNonce="$request_id">';
  sub_filter_once on;

  location /api/ {
    # wie bisher, zusätzlich: Die Angaben setzt allein der Eingang, sonst stünden sie doppelt da.
    proxy_hide_header Strict-Transport-Security;
    proxy_hide_header X-Content-Type-Options;
    proxy_hide_header Referrer-Policy;
    proxy_hide_header Content-Security-Policy;
  }

  location ~* \.(js|css)$ { try_files $uri =404; }
  location / { try_files $uri /index.html; }
```
- [ ] **Step 5:** `HeaderTests` und alle Betriebstests grün; `npm run test:web`, `npm run build:web` grün. **Gegenproben:** (a) `add_header Cache-Control` in `location /` ergänzen → `EveryResponse_…` rot (Schutzangaben fehlen); (b) eine `proxy_hide_header`-Zeile entfernen → rot (doppelt). Wiederherstellen.

### Task 6: Oberfläche im Browser unter der Richtlinie

**Files:** Create: `Tests/Deployment/BrowserTests.cs`; Modify: `Tests/Deployment/Deployment.csproj` (`<PackageReference Include="Microsoft.Playwright" />`)

- [ ] **Step 1: Tests.**

```csharp
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.Deployment.Tests;

[NotInParallel]
public class BrowserTests
{
    private const string Collect =
        "window.__csp=[];document.addEventListener('securitypolicyviolation',"
        + "e=>window.__csp.push(e.violatedDirective+' '+(e.blockedURI||'inline')+' @ '+location.pathname))";

    /// <summary>
    /// Chrome vertraut genau dem öffentlichen Schlüssel des Testzertifikats. Jede andere Zertifikatsprüfung bleibt.
    /// </summary>
    private sealed class Session(IPlaywright playwright, IBrowser browser, IBrowserContext context, IPage page)
        : IAsyncDisposable
    {
        public IPage Page => page;
        public IBrowserContext Context => context;
        public List<string> Violations { get; } = [];

        public static async Task<Session> StartAsync(Stack stack)
        {
            using var certificate = X509Certificate2.CreateFromPem(stack.WebCertificate);
            var pin = Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
            var playwright = await Playwright.CreateAsync();
            var browser = await playwright.Chromium.LaunchAsync(new()
            {
                Channel = Environment.GetEnvironmentVariable("E2E_BROWSER_CHANNEL") ?? "chrome",
                Args = [$"--host-resolver-rules=MAP {Stack.Host} 127.0.0.1", $"--ignore-certificate-errors-spki-list={pin}"],
            });
            var context = await browser.NewContextAsync(new() { BaseURL = stack.PublicUrl, Locale = "de-DE" });
            await context.AddInitScriptAsync(Collect);
            var page = await context.NewPageAsync();
            var session = new Session(playwright, browser, context, page);
            page.Console += (_, message) =>
            {
                if (message.Text.Contains("Content Security Policy", StringComparison.Ordinal))
                    session.Violations.Add("Konsole: " + message.Text);
            };
            return session;
        }

        /// <summary>Nach jeder Ansicht: Verstöße sammeln und prüfen, dass alle Stile wirken.</summary>
        public async Task CheckAsync(string view)
        {
            await page.WaitForTimeoutAsync(300);
            Violations.AddRange((await page.EvaluateAsync<string[]>("window.__csp.splice(0)")).Select(v => $"{view}: {v}"));
            var styled = await page.EvaluateAsync<bool>(
                "() => [...document.querySelectorAll('style')].every(s => s.nonce && s.sheet) "
                + "&& [...document.querySelectorAll('link[rel=stylesheet]')].every(l => l.sheet && l.media !== 'print') "
                + "&& getComputedStyle(document.querySelector('.app-header')).borderImageSource.includes('gradient')");
            if (!styled) Violations.Add($"{view}: Stile fehlen");
        }

        public async ValueTask DisposeAsync()
        {
            await browser.CloseAsync();
            playwright.Dispose();
        }
    }

    private static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static ILocator Field(IPage page, string label) => page.GetByLabel(label, new() { Exact = true });

    private static async Task SignInAsync(IPage page, string address)
    {
        await page.GotoAsync("/login");
        await Field(page, "E-Mail-Adresse").FillAsync(address);
        await Field(page, "Passwort").FillAsync(Visitor.Password);
        await Button(page, "Anmelden").ClickAsync();
    }

    private static async Task AddVirtualAuthenticatorAsync(Session session)
    {
        var devtools = await session.Context.NewCDPSessionAsync(session.Page);
        await devtools.SendAsync("WebAuthn.enable");
        await devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true,
                ["hasUserVerification"] = true, ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
    }

    [Test]
    public async Task Interface_WorksUnderThePolicy()
    {
        var stack = await Stack.GetAsync();
        var admin = await AdminAccount.GetAsync();
        var address = Visitor.NewAddress();
        using (var visitor = new Visitor(stack)) await visitor.CreateAccountAsync(address);
        await stack.RecreateApiAsync(); // frisches Kontingent
        await using (var session = await Session.StartAsync(stack))
        {
            var page = session.Page;
            await AddVirtualAuthenticatorAsync(session);
            // Ohne Conditional UI: Die Anmeldung mit Passkey beginnt erst mit dem Button.
            await session.Context.AddInitScriptAsync(
                "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
            foreach (var path in new[] { "/register", "/forgot-password", "/reset-password?accountId=x&token=y",
                "/confirm-email?accountId=x&token=y", "/login" })
            {
                await page.GotoAsync(path);
                await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
                await session.CheckAsync(path);
            }
            await Expect(page.Locator("app-aurora-background")).ToHaveAttributeAsync("data-state", "moving");
            await Field(page, "Sprache").SelectOptionAsync("en");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sign in" })).ToBeVisibleAsync();
            await session.CheckAsync("/login en");
            await Field(page, "Language").SelectOptionAsync("de");

            await SignInAsync(page, address);
            await Expect(Button(page, "2FA einrichten")).ToBeVisibleAsync();
            await session.CheckAsync("Profil");
            await Button(page, "Passkey hinzufügen").ClickAsync();
            await Expect(page.GetByText("Passkey 1").First).ToBeVisibleAsync();
            await session.CheckAsync("Passkey angelegt");
            await Button(page, "2FA einrichten").ClickAsync();
            await Expect(page.Locator("app-qr-code svg")).ToBeVisibleAsync();
            await session.CheckAsync("2FA mit QR-Code");

            await page.GotoAsync("/settings");
            foreach (var theme in new[] { "slate", "forest", "sunset", "berry", "contrast", "aurora" })
            {
                await page.RunAndWaitForResponseAsync(
                    () => page.Locator($"input[name=colorTheme][value={theme}]").CheckAsync(),
                    r => r.Url.EndsWith("/api/profile/preferences", StringComparison.Ordinal));
                await session.CheckAsync($"Einstellungen {theme}");
            }
            await Button(page, "Abmelden").ClickAsync();
            await Button(page, "Mit Passkey anmelden").ClickAsync();
            await Expect(Button(page, "Abmelden")).ToBeVisibleAsync();
            await session.CheckAsync("Anmeldung mit Passkey");

            await Assert.That(string.Join("\n", session.Violations)).IsEqualTo("");
        }
        await using (var session = await Session.StartAsync(stack))
        {
            var page = session.Page;
            await SignInAsync(page, AdminAccount.Address);
            await Field(page, "App-Code").FillAsync(await admin.NextCodeAsync());
            await Button(page, "Bestätigen").ClickAsync();
            await page.GetByRole(AriaRole.Link, new() { Name = "Administration" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
            await session.CheckAsync("Kontoliste");
            await Field(page, "Suche nach E-Mail oder Anzeigename").FillAsync(address);
            await Button(page, "Suchen").ClickAsync();
            await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
            await Button(page, "Konto sperren").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Dialog)).ToBeVisibleAsync();
            await session.CheckAsync("Rückfrage");

            await Assert.That(string.Join("\n", session.Violations)).IsEqualTo("");
        }
    }

    [Test]
    public async Task InjectedScript_DoesNotRun()
    {
        var stack = await Stack.GetAsync();
        await using var session = await Session.StartAsync(stack);
        var page = session.Page;
        await page.GotoAsync("/login");
        await Expect(Button(page, "Anmelden")).ToBeVisibleAsync();

        await page.EvaluateAsync(
            "() => { const s = document.createElement('script'); s.textContent = 'window.__injected = true'; document.body.append(s); }");
        await page.WaitForTimeoutAsync(300);

        await Assert.That(await page.EvaluateAsync<bool>("() => window.__injected === true")).IsFalse();
        await Assert.That(await page.EvaluateAsync<string[]>("window.__csp"))
            .Contains(v => v.StartsWith("script-src", StringComparison.Ordinal));
    }

    [Test]
    public async Task ForeignPage_CannotFrameTheApplication()
    {
        var stack = await Stack.GetAsync();
        await using var session = await Session.StartAsync(stack);
        var page = session.Page;
        await page.RouteAsync("https://fremd.test/**", route => route.FulfillAsync(new()
        {
            ContentType = "text/html", Body = $"<!doctype html><iframe src=\"{stack.PublicUrl}/login\"></iframe>",
        }));

        await page.GotoAsync("https://fremd.test/");
        await page.WaitForTimeoutAsync(1500);

        foreach (var frame in page.Frames.Where(f => f != page.MainFrame))
            await Assert.That(await frame.Locator("app-root").CountAsync()).IsEqualTo(0);
    }
}
```
- [ ] **Step 2:** `dotnet test --project Tests/Deployment` grün. Meldet der Browser einen Verstoß, erst Ursache bestimmen (Verursacher, Richtlinie). **Haltepunkt:** Lässt er sich nur durch eine gelockerte Richtlinie beheben, anhalten und fragen. Locator, die nicht zur Oberfläche passen, werden an der Oberfläche (`Tests/E2E`, `de.json`) abgeglichen, nicht die Oberfläche an den Test.
- [ ] **Step 3: Gegenproben,** je einzeln: (a) `sub_filter` entfernen → `Interface_…` rot; (b) `inlineCritical` auf `true` → rot (Stile fehlen beziehungsweise Verstoß); (c) `script-src 'self' 'unsafe-inline'` → `InjectedScript_…` rot; (d) `frame-ancestors 'none'` aus der Seitenrichtlinie → `ForeignPage_…` rot. Bleibt (d) grün, ist der Test ohne Aussage und wird korrigiert. Alles mit `cmp` wiederherstellen.

### Task 7: Zuordnung, Doku, Abschluss

- [ ] **Step 1: `Tests/spec-coverage.md`,** 15 Zeilen:

| Scenario | Datei | Test |
|---|---|---|
| Schlüssel liegen verschlüsselt vor | `Tests/Deployment/HardeningTests.cs` | `StoredKeys_AreEncrypted` |
| Zertifikat wechseln | `Tests/Deployment/HardeningTests.cs` | `ChangedCertificate_KeepsTwoFactorUsable` |
| Passendes Zertifikat fehlt | `Tests/Deployment/HardeningTests.cs` | `MissingCertificate_StopsTheApi_WithoutNewKeys` |
| Antworten tragen die Schutzangaben | `Tests/Deployment/HeaderTests.cs` | `EveryResponse_CarriesTheProtectionOnce` |
| Oberfläche funktioniert unter der Richtlinie | `Tests/Deployment/BrowserTests.cs` | `Interface_WorksUnderThePolicy` |
| Eingeschleustes Skript | `Tests/Deployment/BrowserTests.cs` | `InjectedScript_DoesNotRun` |
| Einbetten in eine fremde Seite | `Tests/Deployment/BrowserTests.cs` | `ForeignPage_CannotFrameTheApplication` |
| API kann das Schema nicht ändern | `Tests/Deployment/DatabaseTests.cs` | `ApiAccount_CannotChangeTheSchema` |
| Admin-Protokoll lässt sich nur ergänzen | `Tests/Deployment/DatabaseTests.cs` | `AdminAudit_CanOnlyBeAppended` |
| Anwendung arbeitet mit eingeschränkten Rechten | `Tests/Deployment/DatabaseTests.cs` | `Application_WorksWithRestrictedRights` |
| Verbindung ist verschlüsselt | `Tests/Deployment/DatabaseTests.cs` | `Connections_AreEncrypted` |
| Unverschlüsselte Verbindung | `Tests/Deployment/DatabaseTests.cs` | `PlainConnection_IsRejected` |
| Fremdes Zertifikat der Datenbank | `Tests/Deployment/DatabaseTests.cs` | `ForeignDatabaseCertificate_KeepsTheApiStopped` |
| Container laufen eingeschränkt | `Tests/Deployment/HardeningTests.cs` | `Containers_RunRestricted` |
| Datenbankverbindung ohne Prüfung | `Tests/Api.Tests/ProductionSettingsTests.cs` | `UnverifiedDatabaseConnection_StopsTheStart` |

- [ ] **Step 2: Grenzen messen.** Während der Betriebstests `docker stats --no-stream` mitschreiben; höchster Verbrauch je Dienst in die Ergebnisse. Liegt er über 60 % der Standardgrenze, die Grenze anheben und begründen. Das ist kein Lasttest.
- [ ] **Step 3: Doku.** ADR `docs/adr/0009-haertung-des-zielbetriebs.md` (Zertifikate, Startprüfung, Konten, TLS, Header über Tabellen, Nonce, Einschränkungen; Verworfenes laut Spec; Grenzen: Verwalterkonto kann das Protokoll ändern, Eingang–API unverschlüsselt). README „Zielbetrieb“: Voraussetzungen und alle Secret-Dateien, Erzeugen des Schlüsselzertifikats mit `openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=app-data-protection" -keyout DataProtection__CertificateKey -out DataProtection__Certificate`, **Zertifikatswechsel** (bisheriges Paar an `DataProtection__PreviousCertificates` anhängen und **dauerhaft** behalten: vorhandene Daten bleiben mit alten Schlüsseln geschützt), **Warnung: Verlust macht 2FA unbrauchbar**, Hinweis zu HSTS, Installationen aus Etappe 1 werden nicht umgezogen. README „Notfall“: SQL im Zielbetrieb mit `docker compose … exec db psql -U postgres -d appdb`. Checkliste: Etappe 2 umgesetzt (noch nicht abgenommen), Reste benennen. `devops-agent`-Skill: Erfahrungen ergänzen. Spec: Status, DoD. Plan: Ergebnisse und Abweichungen.
- [ ] **Step 4: Entwicklung unverändert.** `npm run test:web` und `npm run build:web`; `aspire start` mit vorhandenem Volume, API healthy, `admin@example.test` nur lesend unverändert, `aspire stop`.
- [ ] **Step 5:** `scripts/verify.sh` zweimal vollständig grün. Keine `app-prod`-Container oder -Volumes übrig, `app-postgres-data` vorhanden. Änderungen auf Schlüsselblöcke und Schlüsseldateien prüfen. **Commits:** `feat: harden the production runtime` (Code, Betrieb, Tests, Spec) und `docs: record stage 17 results`.

## Was danach offen bleibt
Etappen 3 und 4. Außerdem: Eingang–API unverschlüsselt im Netz der Container; das Verwalterkonto und Serverzugriff können das Admin-Protokoll ändern; bereitgestellte Geheimnisdateien müssen für die Containerbenutzer lesbar sein; nur arm64 getestet; Passkeys im Zielbetrieb weiterhin mit echten Geräten prüfen.

## Ergebnisse (2026-11-27)
- `scripts/verify.sh` zweimal vollständig grün: je 559 Tests (`App.slnx`), 176 Frontend-Tests, 34 Betriebstests.
- Gegenproben rot: Startprüfung entfernt; frühere Zertifikate nicht übergeben; Task 4 a bis f und zusätzlich b2 (API-Konto darf Tabellen anlegen); Header zweimal; Browser a bis d.
- Keine Lockerung der Content-Security-Policy, keine zusätzliche Capability, kein Dienst als Root. Keine neuen Pakete oder Images (`Microsoft.Playwright` aus dem Cache als Referenz der Betriebstests).
- Höchster gemessener Verbrauch (`docker stats`, 99 bis 114 Messungen): API 370 von 768 MiB (48 %) und 61 von 300 Prozessen; Datenbank 49 von 1024 MiB, 16 Prozesse; Eingang 19 von 128 MiB, 16 Prozesse. `migrate` läuft zu kurz für die Messung. Grenzen unverändert. Kein Lasttest.
- Das `openssl`-Kommando der README wurde mit OpenSSL 4.1.0 gegen `KeyEncryption` geprüft.
- `aspire start` mit vorhandenem Volume: API healthy, Anmeldeseite 200, `admin@example.test` und letzte Migration unverändert.
- Images ohne Schlüsseldateien; keine Schlüsselblöcke oder Schlüsseldateien in den Änderungen.

## Abweichungen vom Plan
- `MissingCertificate_…`: `compose run` mischt Statusmeldungen in die Ausgabe. Der Test zählt jetzt über eine Markierung und verlangt mehr als 0 Schlüssel.
- Gegenprobe b blieb zunächst grün, weil die Rechtetests sich fest als `app_api` anmeldeten. Sie lesen jetzt die Zugangsdaten aus dem laufenden API-Container; der Test zum Verwalterkonto prüft auch den Inhalt der Geheimnisdateien.
- Gegenprobe d blieb zunächst grün: Chrome blockierte die nachgestellte fremde Seite schon durch „Local Network Access“. Die Seite wird jetzt auf `127.0.0.1` ausgeliefert, und der Test verlangt eine Antwort der Anwendung mit 200. Der Browser wird dafür nicht gelockert.
- Gegenprobe Browser b scheiterte zuerst am Nordlicht. Ein Zusatzlauf ohne diese Prüfung belegte die erwarteten Verstöße.
- Das Skript für die Gegenproben stellte Dateien anfangs mit altem Zeitstempel wieder her; ein Folgelauf nutzte dadurch eine veraltete Übersetzung. Behoben, betroffene Läufe (b2, c) wiederholt.
- README ergänzt: Das Schlüsselzertifikat nur im Ordner für die Geheimnisse erzeugen.
