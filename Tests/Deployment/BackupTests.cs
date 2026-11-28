using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class BackupTests
{
    [Test]
    [Arguments("INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('x','x',now())")]
    [Arguments("UPDATE \"AspNetUsers\" SET \"Email\" = 'x'")]
    [Arguments("DELETE FROM \"AdminAudit\"")]
    [Arguments("TRUNCATE \"AspNetUsers\" CASCADE")]
    [Arguments("CREATE TABLE boese(a int)")]
    [Arguments("CREATE TEMP TABLE boese(a int)")]
    [Arguments("DROP TABLE \"AspNetUsers\"")]
    [Arguments("CREATE ROLE boese")]
    [Arguments("SELECT nextval('\"AdminAudit_Id_seq\"')")]
    public async Task BackupAccount_CanOnlyRead(string sql)
    {
        var stack = await Stack.GetAsync();
        // Die Zugangsdaten, die der Dienst der Sicherung tatsächlich bekommt.
        // Mit Markierungen, weil die Ausgabe auch Meldungen von Compose enthält.
        var output = await stack.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "backup", "-c",
            "printf 'konto=%s:%s=' \"$PGUSER\" \"$(cat /run/secrets/db_backup_password)\"");
        var account = System.Text.RegularExpressions.Regex.Match(output, "konto=(\\w+):(\\w+)=");
        var (user, password) = (account.Groups[1].Value, account.Groups[2].Value);

        var read = await DatabaseTests.SqlAsync(stack, user, password, "SELECT count(*) FROM \"AspNetUsers\"");
        var result = await DatabaseTests.SqlAsync(stack, user, password, sql);

        await Assert.That(read.Code).IsEqualTo(0);
        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output.Contains("permission denied") || result.Output.Contains("must be owner")).IsTrue();
    }

    internal static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment)> ArrangeAsync()
    {
        var stack = await Stack.GetAsync();
        await BackupKeys.EnsureAsync(stack);
        var folder = SharedFolder.Create("app-backups-");
        return (stack, folder, new() { ["BACKUP_DIR"] = folder });
    }

    internal static string[] Backups(string folder) => [.. Directory.GetDirectories(folder, "app-backup-*")
        .Select(path => Path.GetFileName(path)).Order()];

    internal static string Snapshot(string folder) => string.Join('\n',
        Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Order().Select(e => File.Exists(e)
            ? $"{e} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(e)))}" : e));

    [Test]
    public async Task Backup_RunsWhileTheApplicationServes()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);

        var backup = stack.OpsAsync(environment, "backup");
        var answers = new List<HttpStatusCode>();
        do
        {
            answers.Add((await visitor.GetAsync("/api/auth/antiforgery")).StatusCode);
            await Task.Delay(300);
        }
        while (!backup.IsCompleted);
        var result = await backup;

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(answers.Distinct().Single()).IsEqualTo(HttpStatusCode.NoContent);
        var name = Backups(folder).Single();
        await Assert.That(string.Join(' ', Directory.GetFiles(Path.Combine(folder, name))
            .Select(path => Path.GetFileName(path)).Order())).IsEqualTo("db.dump.gpg keys.tar.gpg manifest manifest.sig");
        await Assert.That(Directory.GetFileSystemEntries(folder).Length).IsEqualTo(1); // kein Zwischenstand
    }

    [Test]
    public async Task Backup_RevealsNothing()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsEqualTo(0);
        var everything = string.Concat(Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(f))));
        foreach (var text in new[] { address, "AspNetUsers", "AQAAAA", "<key id=", "PGDMP", stack.BackupPassword })
        {
            await Assert.That(everything.Contains(text, StringComparison.Ordinal)).IsFalse();
            await Assert.That(result.Output).DoesNotContain(text);
        }
    }

    [Test]
    public async Task FailedBackup_LeavesEarlierOnes()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var before = Snapshot(folder);
        await Task.Delay(1100); // sonst träfe der zweite Lauf auf denselben Namen
        try
        {
            await stack.RequireAsync("stop", "db");

            var result = await stack.OpsAsync(environment, "backup");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("Datenbank konnte nicht gesichert werden");
            await Assert.That(result.Output).DoesNotContain(stack.BackupPassword);
            await Assert.That(Snapshot(folder)).IsEqualTo(before);
        }
        finally { await stack.UpAsync(); }
    }

    [Test]
    [Arguments("backup_encryption.pub", "")]
    [Arguments("backup_encryption.pub", "unsinn")]
    [Arguments("backup_signing.key", "")]
    [Arguments("backup_signing.key", "unsinn")]
    public async Task UnusableKeys_WriteNothing(string name, string content)
    {
        var (stack, folder, environment) = await ArrangeAsync();
        stack.Write($"secrets/{name}", content);
        try
        {
            var result = await stack.OpsAsync(environment, "backup");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains(name);
            await Assert.That(Directory.GetFileSystemEntries(folder)).IsEmpty();
        }
        finally { await BackupKeys.EnsureAsync(stack); }
    }

    private static async Task<(Stack Stack, string Folder, Dictionary<string, string> Environment, string Name)> WithBackupAsync()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        var result = await stack.OpsAsync(environment, "backup");
        await Assert.That(result.Code).IsEqualTo(0);
        return (stack, folder, environment, Backups(folder).Single());
    }

    [Test]
    public async Task CurrentBackup_PassesTheCheck()
    {
        var (stack, _, environment, name) = await WithBackupAsync();

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(check.Output).Contains(name).And.Contains("Alter");
    }

    [Test]
    public async Task OldBackup_FailsTheCheck_EvenWhenItsFilesAreNew()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var old = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromHours(27));
        CraftedBackup.Remove(folder, name); // übrig bleibt eine alte Sicherung mit neuen Dateien

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains("zu alt").And.Contains(old);
    }

    [Test]
    public async Task NoBackup_FailsTheCheck()
    {
        var (stack, _, environment) = await ArrangeAsync();

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains("Keine Sicherung");
    }

    [Test]
    [Arguments("damaged", "verändert")]
    [Arguments("foreign", "Signatur")]
    [Arguments("unsigned", "unvollständig")]
    [Arguments("renamed", "Zeitpunkt passt nicht")]
    [Arguments("future", "Zukunft")]
    public async Task UntrustedLatestBackup_FailsTheCheck(string kind, string reason)
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        await Task.Delay(1100); // neuer Zeitpunkt im Namen
        switch (kind)
        {
            case "damaged":
                var damaged = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero);
                Alter(Path.Combine(folder, damaged, "db.dump.gpg"), content => [.. content, 1]);
                break;
            case "foreign":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, "foreign-sign.key");
                break;
            case "unsigned":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, "-");
                break;
            case "renamed":
                Directory.Move(Path.Combine(folder, name),
                    Path.Combine(folder, $"app-backup-{CraftedBackup.Stamp(TimeSpan.FromMinutes(-1))}"));
                break;
            case "future":
                await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromHours(-2));
                break;
        }

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(1);
        await Assert.That(check.Output).Contains(reason);
    }

    /// <summary>Die Dateien gehören dem Benutzer des Containers; der Test ersetzt sie durch eine veränderte Kopie.</summary>
    internal static void Alter(string file, Func<byte[], byte[]> change)
    {
        var content = File.ReadAllBytes(file);
        File.Delete(file);
        File.WriteAllBytes(file, change(content));
    }

    [Test]
    public async Task MissingFolder_MakesTheCheckImpossible()
    {
        var (stack, folder, environment) = await ArrangeAsync();
        environment["BACKUP_DIR"] = Path.Combine(folder, "gibt-es-nicht");

        var check = await stack.OpsAsync(environment, "check");

        await Assert.That(check.Code).IsEqualTo(2);
        await Assert.That(Directory.Exists(environment["BACKUP_DIR"])).IsFalse();
    }

    [Test]
    public async Task ExpiredBackups_AreDeleted()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var expired = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(15));
        var kept = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(13));
        // Rest eines abgebrochenen Laufs, nur mit bekannten Dateien.
        var leftover = Directory.CreateDirectory(Path.Combine(folder,
            $".partial-app-backup-{CraftedBackup.Stamp(TimeSpan.FromDays(15))}.Ab12Cd")).FullName;
        File.WriteAllText(Path.Combine(leftover, "db.dump.gpg"), "rest");
        SharedFolder.Open(leftover);
        await Task.Delay(1100);

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(Backups(folder)).DoesNotContain(expired);
        await Assert.That(Backups(folder)).Contains(kept).And.Contains(name);
        await Assert.That(Backups(folder).Length).IsEqualTo(3);
        await Assert.That(Directory.Exists(leftover)).IsFalse();
    }

    [Test]
    public async Task FailedBackup_DeletesNothing()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var expired = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(40));
        stack.Write("secrets/db_backup_password", "falsches-kennwort");
        try
        {
            await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsNotEqualTo(0);

            await Assert.That(Backups(folder)).Contains(expired);
        }
        finally { stack.Write("secrets/db_backup_password", stack.BackupPassword); }
    }

    [Test]
    public async Task OtherFiles_AreKept()
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        var mixed = await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(30));
        SharedFolder.Open(Path.Combine(folder, mixed));
        File.WriteAllText(Path.Combine(folder, mixed, "notiz.txt"), "bleibt"); // fremde Datei darin
        var other = Directory.CreateDirectory(Path.Combine(folder, "app-backup-20200101T000000Z")).FullName;
        File.WriteAllText(Path.Combine(other, "bild.jpg"), "bleibt");
        SharedFolder.Open(other);
        var leftover = Directory.CreateDirectory(Path.Combine(folder, ".partial-app-backup-20200101T000000Z.Ab12Cd")).FullName;
        File.WriteAllText(Path.Combine(leftover, "db.dump.gpg"), "bleibt");
        File.WriteAllText(Path.Combine(leftover, "fremd.txt"), "bleibt");
        SharedFolder.Open(leftover);
        var loose = Path.Combine(folder, "alt.txt");
        File.WriteAllText(loose, "bleibt");
        File.SetLastWriteTimeUtc(loose, DateTime.UtcNow.AddYears(-1));
        string State() => Snapshot(Path.Combine(folder, mixed)) + Snapshot(other) + Snapshot(leftover);
        var before = State();
        await Task.Delay(1100);

        await Assert.That((await stack.OpsAsync(environment, "backup")).Code).IsEqualTo(0);

        await Assert.That(State()).IsEqualTo(before);
        await Assert.That(File.ReadAllText(loose)).IsEqualTo("bleibt");
    }

    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("1.5")]
    [Arguments("viele")]
    [Arguments("")]
    public async Task InvalidRetention_DeletesAndWritesNothing(string days)
    {
        var (stack, folder, environment, name) = await WithBackupAsync();
        await CraftedBackup.CreateAsync(folder, name, TimeSpan.FromDays(40));
        var before = Snapshot(folder);
        environment["BACKUP_RETENTION_DAYS"] = days;
        await Task.Delay(1100);

        var result = await stack.OpsAsync(environment, "backup");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("BACKUP_RETENTION_DAYS");
        await Assert.That(Snapshot(folder)).IsEqualTo(before);
    }
}
