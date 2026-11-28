namespace App.Deployment.Tests;

/// <summary>Wegwerf-Schlüssel für Sicherungen, erzeugt wie in der Anleitung mit GnuPG aus dem vorhandenen Image.</summary>
public static class BackupKeys
{
    internal const string Image =
        "postgres:18.6@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42";
    public const string Passphrase = "nur-fuer-den-test";

    private const string Script = """
        set -eu
        cd /out
        make() { # name verwendung passwort
          export GNUPGHOME=$(mktemp -d /tmp/k.XXXXXX)
          gpg -q --batch --pinentry-mode loopback --passphrase "$3" --quick-generate-key "$1 <$1@test.invalid>" rsa3072 "$2" never
          gpg -q --batch --armor --export > "$1.pub"
          gpg -q --batch --pinentry-mode loopback --passphrase "$3" --armor --export-secret-keys > "$1.key"
        }
        make sign sign ""
        make enc encr "$PASSPHRASE"
        make foreign-sign sign ""
        make foreign-enc encr ""
        chmod 644 ./*
        """;

    private static readonly Lazy<Task<string>> Folder = new(GenerateAsync);

    private static async Task<string> GenerateAsync()
    {
        var folder = SharedFolder.Create("app-backup-keys-");
        var result = await Docker.RunAsync(["run", "--rm", "--pull", "never", "--network", "none",
            "--tmpfs", "/tmp", "-e", $"PASSPHRASE={Passphrase}", "-v", $"{folder}:/out",
            "--entrypoint", "bash", Image, "-c", Script]);
        return result.Code == 0 ? folder : throw new InvalidOperationException($"Schlüssel: {result.Output}");
    }

    public static async Task<string> PathAsync(string file) => Path.Combine(await Folder.Value, file);

    /// <summary>Legt die Schlüssel so ab, wie der Betrieb es tut: Server und Wiederherstellung getrennt.</summary>
    public static async Task EnsureAsync(Stack stack)
    {
        async Task CopyAsync(string from, string to) => stack.Write(to, await File.ReadAllTextAsync(await PathAsync(from)));
        await CopyAsync("sign.key", "secrets/backup_signing.key");
        await CopyAsync("sign.pub", "secrets/backup_signing.pub");
        await CopyAsync("enc.pub", "secrets/backup_encryption.pub");
        await CopyAsync("enc.key", "restore/restore_decryption.key");
        await CopyAsync("sign.pub", "restore/restore_signing.pub");
        stack.Write("restore/restore_passphrase", Passphrase);
    }
}

public static class SharedFolder
{
    /// <summary>Ordner, in den die Container als fremde Benutzer schreiben dürfen.</summary>
    public static string Create(string prefix)
    {
        var path = Directory.CreateTempSubdirectory(prefix).FullName;
        Open(path);
        return path;
    }

    public static void Open(string path)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, (UnixFileMode)511); // 0777, nur Wegwerfordner der Tests
    }
}

/// <summary>Alte, fremde oder kaputte Sicherungen entstehen von außen; die Skripte haben dafür keine Hintertür.</summary>
public static class CraftedBackup
{
    public static string Stamp(TimeSpan age) => (DateTimeOffset.UtcNow - age).ToString("yyyyMMdd'T'HHmmss'Z'");

    public static async Task<string> CreateAsync(
        string folder, string from, TimeSpan age, string signingKey = "sign.key", bool brokenDatabase = false)
    {
        var created = Stamp(age);
        var keys = Path.GetDirectoryName(await BackupKeys.PathAsync("sign.key"))!;
        var result = await Docker.RunAsync(["run", "--rm", "--pull", "never", "--network", "none", "--user", "1654:1654",
            "--tmpfs", "/tmp", "-v", $"{folder}:/backup", "-v", $"{keys}:/craft:ro",
            "-v", $"{Path.Combine(Docker.Root, "deploy/backup")}:/opt/backup:ro",
            "-v", $"{Path.Combine(Docker.Root, "Tests/Deployment/craft-backup.sh")}:/craft.sh:ro",
            "--entrypoint", "bash", BackupKeys.Image, "/craft.sh", from, created, signingKey,
            .. brokenDatabase ? new[] { "broken" } : []]);
        return result.Code == 0 ? $"app-backup-{created}" : throw new InvalidOperationException(result.Output);
    }

    /// <summary>Entfernt die echte Vorlage, damit die nachgestellte die neueste ist.</summary>
    public static void Remove(string folder, string name) => Directory.Delete(Path.Combine(folder, name), recursive: true);
}
