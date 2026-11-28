using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace App.Deployment.Tests;

/// <summary>
/// Die Zusammenstellung wie im Betrieb, in einem eigenen Compose-Projekt mit Wegwerfwerten. Abgeräumt werden nur
/// Projekte, deren Name mit "app-prod-test" beginnt; die Entwicklungsdaten gehören zu keinem Compose-Projekt.
/// </summary>
public sealed class Stack
{
    private const string TestPrefix = "app-prod-test";
    public const string Host = "app.test";
    public const string MailUser = "app-test";

    private static readonly Lazy<Task<Stack>> Shared = new(() => CreateAsync(TestPrefix, "172.31.199"));

    public static Task<Stack> GetAsync() => Shared.Value;

    private readonly string _project;
    private readonly bool _ownsAuthority = true;

    public string Folder { get; }
    public string Secrets => Path.Combine(Folder, "secrets");
    public int HttpPort { get; }
    public int HttpsPort { get; }
    public string PublicUrl => $"https://{Host}:{HttpsPort}";
    public Mailpit Mail { get; }
    public Mailpit PlainMail { get; }
    public Mailpit RevokedMail { get; }
    public TestAuthority Authority { get; }
    public string MailPassword { get; }
    public string DatabasePassword { get; }
    public string OwnerPassword { get; }
    public string ApiPassword { get; }
    public string BackupPassword { get; }
    public string WebCertificate { get; }
    public (string Certificate, string Key) KeyCertificate { get; private set; }

    private Stack(string project, string subnet)
    {
        _project = project;
        Folder = Directory.CreateTempSubdirectory("app-deploy-").FullName;
        Authority = new TestAuthority();
        MailPassword = Random();
        (DatabasePassword, OwnerPassword, ApiPassword) = (Random(), Random(), Random());
        BackupPassword = Random();
        (HttpPort, HttpsPort) = (FreePort(), FreePort());
        var (mailUi, plainUi, revokedUi) = (FreePort(), FreePort(), FreePort());
        (Mail, PlainMail, RevokedMail) = (new Mailpit(mailUi), new Mailpit(plainUi), new Mailpit(revokedUi));

        var web = Authority.Issue(Host);
        WebCertificate = web.Certificate;
        var database = Authority.Issue("db");
        KeyCertificate = NewKeyCertificate();
        var mail = Authority.Issue("mail");
        var revoked = Authority.Issue("revokedmail", revoked: true);
        Write("mail/revoked.crt", revoked.Certificate);
        Write("mail/revoked.key", revoked.Key);
        Write("secrets/tls.crt", web.Certificate);
        Write("secrets/tls.key", web.Key);
        Write("secrets/postgres_password", DatabasePassword);
        Write("secrets/db_owner_password", OwnerPassword);
        Write("secrets/db_api_password", ApiPassword);
        Write("secrets/db_backup_password", BackupPassword);
        // Echte Schlüssel legt erst BackupKeys.EnsureAsync an.
        Write("secrets/backup_signing.key", "");
        Write("secrets/backup_signing.pub", "");
        Write("secrets/backup_encryption.pub", "");
        Write("secrets/ConnectionStrings__appdb", ConnectionString("app_api", ApiPassword));
        Write("secrets/ConnectionStrings__migrate", ConnectionString("app_owner", OwnerPassword));
        Write("secrets/db.crt", database.Certificate);
        Write("secrets/db.key", database.Key);
        Write("secrets/db-ca.crt", Authority.Certificate.ExportCertificatePem());
        Write("secrets/DataProtection__Certificate", KeyCertificate.Certificate);
        Write("secrets/DataProtection__CertificateKey", KeyCertificate.Key);
        Write("secrets/DataProtection__PreviousCertificates", "");
        Write("secrets/Smtp__Password", MailPassword);
        Write("mail/mail.crt", mail.Certificate);
        Write("mail/mail.key", mail.Key);
        Write("mail/auth", $"{MailUser}:{MailPassword}\n");
        Write("ca/ca.crt", Authority.Certificate.ExportCertificatePem());
        Write("crl/ca.crl", Authority.RevocationList());
        foreach (var name in new[] { "backups", "restore" })
            SharedFolder.Open(Directory.CreateDirectory(Path.Combine(Folder, name)).FullName);
        // Für das Hostskript: gehört nur dem eigenen Konto.
        Directory.CreateDirectory(Path.Combine(Folder, "logs"));
        Write(".env", string.Join('\n',
            $"PUBLIC_HOST={Host}", $"PUBLIC_URL={PublicUrl}", $"PASSKEY_DOMAIN={Host}",
            "SMTP_ENDPOINT=tcp://mail:1025", "SMTP_FROM=app@app.test", $"SMTP_USER={MailUser}",
            $"SECRETS_DIR={Secrets}", $"CA_DIR={Path.Combine(Folder, "ca")}", $"MAIL_DIR={Path.Combine(Folder, "mail")}",
            $"BACKUP_DIR={Path.Combine(Folder, "backups")}", $"RESTORE_DIR={Path.Combine(Folder, "restore")}",
            $"CRL_DIR={Path.Combine(Folder, "crl")}", $"LOG_DIR={Path.Combine(Folder, "logs")}",
            $"MAIL_UI_PORT={mailUi}", $"PLAIN_UI_PORT={plainUi}",
            $"REVOKED_UI_PORT={revokedUi}",
            $"HTTP_PORT=127.0.0.1:{HttpPort}", $"HTTPS_PORT=127.0.0.1:{HttpsPort}",
            $"EDGE_SUBNET={subnet}.0/24", $"EDGE_DYNAMIC_RANGE={subnet}.128/25", $"PROXY_ADDRESS={subnet}.10") + "\n");
    }

    private Stack(string project, Stack source, string subnet)
    {
        _project = project;
        _ownsAuthority = false;
        Folder = Directory.CreateTempSubdirectory("app-deploy-").FullName;
        Authority = source.Authority;
        (MailPassword, DatabasePassword, OwnerPassword, ApiPassword, BackupPassword) = (source.MailPassword,
            source.DatabasePassword, source.OwnerPassword, source.ApiPassword, source.BackupPassword);
        (HttpPort, HttpsPort, WebCertificate, KeyCertificate) =
            (source.HttpPort, source.HttpsPort, source.WebCertificate, source.KeyCertificate);
        (Mail, PlainMail, RevokedMail) = (source.Mail, source.PlainMail, source.RevokedMail);

        // Wie im Betrieb: Geheimnisse, Zertifikate und Einstellungen kommen aus der getrennten Sicherung.
        foreach (var file in Directory.GetFiles(source.Folder, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(source.Folder, file);
            if (!name.StartsWith("backups", StringComparison.Ordinal) && !name.StartsWith("logs", StringComparison.Ordinal)
                && name != ".env") Write(name, File.ReadAllBytes(file));
        }
        foreach (var name in new[] { "backups", "restore" })
            SharedFolder.Open(Directory.CreateDirectory(Path.Combine(Folder, name)).FullName);
        Directory.CreateDirectory(Path.Combine(Folder, "logs"));
        var settings = File.ReadAllText(Path.Combine(source.Folder, ".env")).Replace(source.Folder, Folder)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !l.StartsWith("EDGE_", StringComparison.Ordinal) && !l.StartsWith("PROXY_", StringComparison.Ordinal));
        Write(".env", string.Join('\n', [.. settings,
            $"EDGE_SUBNET={subnet}.0/24", $"EDGE_DYNAMIC_RANGE={subnet}.128/25", $"PROXY_ADDRESS={subnet}.10"]) + "\n");
    }

    /// <summary>
    /// Ein leeres Ziel mit den getrennt gesicherten Zertifikaten und Geheimnissen der Quelle und derselben Adresse.
    /// Eingang und Mailserver brauchen dieselben Anschlüsse: vor dem Start dort die Quelle anhalten.
    /// </summary>
    public Stack CloneAsTarget(string suffix, string subnet) => new($"{TestPrefix}-{suffix}", this, subnet);

    public static string ConnectionString(string user, string password) =>
        $"Host=db;Database=appdb;Username={user};Password={password};SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt";

    /// <summary>Selbstsigniert wie in der Anleitung für den Betrieb; verschlüsselt die Schlüssel der Anwendung.</summary>
    public static (string Certificate, string Key) NewKeyCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=app-test-keys", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        return (certificate.ExportCertificatePem(), rsa.ExportPkcs8PrivateKeyPem());
    }

    /// <summary>Wie im Betrieb: Das bisherige Paar bleibt unter den früheren, das neue wird das aktuelle.</summary>
    public void ChangeKeyCertificate((string Certificate, string Key) next)
    {
        var previous = File.ReadAllText(Path.Combine(Secrets, "DataProtection__PreviousCertificates"));
        Write("secrets/DataProtection__PreviousCertificates",
            $"{previous}{KeyCertificate.Certificate}\n{KeyCertificate.Key}\n");
        Write("secrets/DataProtection__Certificate", next.Certificate);
        Write("secrets/DataProtection__CertificateKey", next.Key);
        KeyCertificate = next;
    }

    public Action SnapshotKeyCertificates()
    {
        string[] names = ["DataProtection__Certificate", "DataProtection__CertificateKey", "DataProtection__PreviousCertificates"];
        var saved = names.Select(name => (name, Content: File.ReadAllText(Path.Combine(Secrets, name)))).ToList();
        return () => saved.ForEach(file => Write($"secrets/{file.name}", file.Content));
    }

    private static async Task<Stack> CreateAsync(string project, string subnet)
    {
        var stack = new Stack(project, subnet);
        await stack.DownAsync(); // Reste eines abgebrochenen Laufs
        await stack.UpAsync();
        return stack;
    }

    /// <summary>Ein zweites, eigenes Projekt für Versuche, die den gemeinsamen Betrieb stören würden.</summary>
    public static Stack Separate(string suffix, string subnet) => new($"{TestPrefix}-{suffix}", subnet);

    public void Write(string name, string content) => Write(name, Encoding.UTF8.GetBytes(content));

    private void Write(string name, byte[] content)
    {
        var path = Path.Combine(Folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        // Die Prozesse in den Containern laufen als eigene Benutzer. Die Werte sind Wegwerfwerte.
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite
                | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    public IReadOnlyList<string> ComposeOptions =>
    [
        "-p", _project, "-f", "deploy/compose.yaml", "-f", "Tests/Deployment/compose.test.yaml",
        "--env-file", Path.Combine(Folder, ".env"),
    ];

    public Task<CommandResult> ComposeAsync(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null) =>
        Docker.RunAsync(["compose", .. ComposeOptions, .. arguments], environment);

    /// <summary>Wie der Betrieb: das Hostskript, mit den Compose-Optionen dieses Projekts.</summary>
    public Task<CommandResult> OpsAsync(IReadOnlyDictionary<string, string>? environment, params string[] arguments) =>
        Docker.RunScriptAsync(["deploy/ops.sh", .. arguments, "--", .. ComposeOptions], environment);

    public async Task<string> RequireAsync(params string[] arguments)
    {
        var result = await ComposeAsync(arguments);
        return result.Code == 0 ? result.Output
            : throw new InvalidOperationException($"compose {string.Join(' ', arguments)}: {result.Output}");
    }

    public async Task UpAsync(params string[] more)
    {
        var result = await ComposeAsync(["up", "-d", "--build", "--wait", .. more]);
        if (result.Code == 0) return;
        var logs = await ComposeAsync(["logs", "--no-color", "--tail", "60", "migrate", "api", "web"]);
        throw new InvalidOperationException($"Start fehlgeschlagen:\n{result.Output}\n{logs.Output}");
    }

    /// <summary>API mit abweichenden Einstellungen neu erstellen; ohne Angaben gilt wieder der Normalzustand.</summary>
    public async Task RecreateApiAsync(IReadOnlyDictionary<string, string>? environment = null)
    {
        var result = await ComposeAsync(["up", "-d", "--wait", "--force-recreate", "--no-deps", "api"], environment);
        if (result.Code != 0) throw new InvalidOperationException($"API-Neustart fehlgeschlagen:\n{result.Output}");
    }

    public Task<CommandResult> DeliveryAsync(string command) =>
        ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", command]);

    /// <summary>Mailserver stoppen oder neu starten; sein Postfach liegt im Arbeitsspeicher.</summary>
    public Task StopMailAsync() => RequireAsync("stop", "mail");

    public async Task StartMailAsync(IReadOnlyDictionary<string, string>? environment = null)
    {
        // "--wait" nutzt die Prüfung des Images. Sonst nimmt Docker am Anschluss schon an, bevor der Server antwortet.
        var result = await ComposeAsync(["up", "-d", "--wait", "--no-deps", "--force-recreate", "mail"], environment);
        if (result.Code != 0) throw new InvalidOperationException($"Mailserver startet nicht:\n{result.Output}");
    }

    public async Task<string> ContainerAsync(string service) =>
        (await RequireAsync("ps", "-a", "-q", service)).Trim();

    public async Task DownAsync()
    {
        if (!_project.StartsWith(TestPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException($"Nur Testprojekte werden abgeräumt, nicht \"{_project}\".");
        await ComposeAsync(["down", "-v", "--remove-orphans"]);
    }

    public async Task DisposeAsync()
    {
        await DownAsync();
        if (_ownsAuthority) Authority.Dispose();
        Directory.Delete(Folder, recursive: true);
    }

    [After(TestSession)]
    public static async Task CleanUpAsync()
    {
        if (Shared.IsValueCreated && Shared.Value.IsCompletedSuccessfully) await (await Shared.Value).DisposeAsync();
    }

    private static string Random() => Convert.ToHexString(RandomNumberGenerator.GetBytes(18));

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
