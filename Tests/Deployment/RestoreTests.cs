using System.Net;

namespace App.Deployment.Tests;

/// <summary>Prüfungen, die am Ziel nichts ändern dürfen: Dafür genügt ein leeres Ziel ohne API und Eingang.</summary>
[NotInParallel]
public class RestoreRejectionTests
{
    private static async Task<(Stack Target, string Folder, Dictionary<string, string> Environment, string Name)> ArrangeAsync()
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var target = source.CloneAsTarget("reject", "172.31.202");
        await target.DownAsync();
        return (target, folder, environment, BackupTests.Backups(folder).Single());
    }

    /// <summary>Relationen in der Datenbank und Dateien im Schlüssel-Volume.</summary>
    internal static async Task<string> TargetStateAsync(Stack target)
    {
        var relations = await DatabaseTests.AdminSqlAsync(target, "SELECT count(*) FROM pg_class c JOIN pg_namespace n "
            + "ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('pg_catalog','information_schema','pg_toast')");
        var keys = await target.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "api",
            "-c", "echo \"anzahl=$(ls -A /var/lib/app/keys | wc -l)=\"");
        return $"{relations}/{System.Text.RegularExpressions.Regex.Match(keys, "anzahl=\\s*(\\d+)=").Groups[1].Value}";
    }

    private static async Task RejectsAsync(Stack target, Dictionary<string, string> environment, string name, string reason)
    {
        try
        {
            var result = await target.OpsAsync(environment, "restore", name, "--confirm");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains(reason);
            await Assert.That(result.Output).DoesNotContain(BackupKeys.Passphrase).And.DoesNotContain(target.OwnerPassword);
            await Assert.That(await TargetStateAsync(target)).IsEqualTo("0/0");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    [Arguments("foreign-sign.key", "Signatur")]
    [Arguments("-", "unvollständig")]
    public async Task ForeignBackup_IsRejected(string signingKey, string reason)
    {
        var (target, folder, environment, name) = await ArrangeAsync();
        await Task.Delay(1100);
        var crafted = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, signingKey);

        await RejectsAsync(target, environment, crafted, reason);
    }

    [Test]
    [Arguments("append")]
    [Arguments("truncate")]
    public async Task AlteredBackup_IsRejected(string change)
    {
        var (target, folder, environment, name) = await ArrangeAsync();
        BackupTests.Alter(Path.Combine(folder, name, "db.dump.gpg"),
            content => change == "append" ? [.. content, 1] : content[..(content.Length / 2)]);

        await RejectsAsync(target, environment, name, "verändert");
    }

    [Test]
    public async Task WrongDecryptionKey_IsRejected()
    {
        var (target, _, environment, name) = await ArrangeAsync();
        target.Write("restore/restore_decryption.key", await File.ReadAllTextAsync(await BackupKeys.PathAsync("foreign-enc.key")));

        await RejectsAsync(target, environment, name, "lässt sich nicht entschlüsseln");
    }

    [Test]
    public async Task WithoutConfirmation_OnlyTheTimeIsShown()
    {
        var (target, _, environment, name) = await ArrangeAsync();
        try
        {
            var result = await target.OpsAsync(environment, "restore", name);

            await Assert.That(result.Code).IsEqualTo(0);
            await Assert.That(result.Output).Contains("Sicherung vom").And.Contains("Noch nichts geändert");
            await Assert.That(await TargetStateAsync(target)).IsEqualTo("0/0");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    public async Task NameOutsideThePattern_IsRejected()
    {
        var (target, _, environment, _) = await ArrangeAsync();

        await RejectsAsync(target, environment, "../etc", "kein Name einer Sicherung");
    }
}

/// <summary>Einmal sichern und wiederherstellen; jedes Scenario prüft einen Teil des Ergebnisses.</summary>
public sealed class RestoredWorld
{
    public const string Address = "restore-2fa@example.test";
    public const string PasskeyAddress = "restore-passkey@example.test";
    public const string ResetAddress = "restore-reset@example.test";
    public const string OpenAddress = "restore-offen@example.test";

    public required Stack Source { get; init; }
    public required Stack Target { get; init; }
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required Dictionary<string, string> Environment { get; init; }
    public required Visitor OldSession { get; init; }
    public required (string AccountId, string Token) OldResetLink { get; init; }
    public required string TwoFactorKey { get; init; }
    public required long UsedWindow { get; init; }
    public required BrowserSession Browser { get; init; }
    public required string AuditCount { get; init; }

    private static readonly Lazy<Task<RestoredWorld>> Shared = new(CreateAsync);
    public static Task<RestoredWorld> GetAsync() => Shared.Value;

    private static async Task<RestoredWorld> CreateAsync()
    {
        await Stack.GetAsync(); // die Images sind gebaut
        var source = Stack.Separate("backup", "172.31.201");
        await BackupKeys.EnsureAsync(source);
        await source.DownAsync();
        await source.UpAsync();

        // Konto mit 2FA, angemeldet: Diese Sitzung gilt beim Sichern.
        var oldSession = new Visitor(source);
        await oldSession.CreateAccountAsync(Address);
        (await oldSession.SignInAsync(Address)).EnsureSuccessStatusCode();
        var setup = await Visitor.JsonAsync(await oldSession.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        var used = App.Specs.Support.Totp.Window();
        (await oldSession.PostAsync("/api/auth/two-factor/enable", new { code = App.Specs.Support.Totp.CodeAt(key, used) }))
            .EnsureSuccessStatusCode();
        await Assert.That((await oldSession.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Konto mit Passkey, angelegt im Browser.
        using (var visitor = new Visitor(source)) await visitor.CreateAccountAsync(PasskeyAddress);
        var browser = await BrowserSession.StartAsync(source);
        await BrowserSession.AddVirtualAuthenticatorAsync(browser);
        await browser.Context.AddInitScriptAsync(
            "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");
        await BrowserSession.SignInAsync(browser.Page, PasskeyAddress);
        await BrowserSession.Button(browser.Page, "Passkey hinzufügen").ClickAsync();
        await Microsoft.Playwright.Assertions.Expect(browser.Page.GetByText("Passkey 1").First).ToBeVisibleAsync();
        await BrowserSession.Button(browser.Page, "Abmelden").ClickAsync();

        // Ein versendeter Link, dann je eine gescheiterte und eine offene Nachricht.
        using var other = new Visitor(source);
        await other.CreateAccountAsync(ResetAddress);
        (await other.PostAsync("/api/auth/forgot-password", new { email = ResetAddress })).EnsureSuccessStatusCode();
        var link = await source.Mail.LinkAsync(ResetAddress, "/reset-password");
        await other.RegisterAsync($"restore-{Guid.NewGuid():N}@abgelehnt.test");
        await EventuallyAsync(source, "SELECT count(*) FROM wolverine_dead_letters", "1");
        await source.StopMailAsync();
        await other.RegisterAsync(OpenAddress);
        await EventuallyAsync(source,
            "SELECT count(*) FROM wolverine_incoming_envelopes WHERE status <> 'Handled' AND attempts >= 1", "1");
        await DatabaseTests.AdminSqlAsync(source,
            "INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('vor-der-sicherung','Test',now())");
        var audit = await DatabaseTests.AdminSqlAsync(source, "SELECT count(*) FROM \"AdminAudit\"");

        var folder = SharedFolder.Create("app-backups-");
        var environment = new Dictionary<string, string> { ["BACKUP_DIR"] = folder };
        var backup = await source.OpsAsync(environment, "backup");
        if (backup.Code != 0) throw new InvalidOperationException(backup.Output);
        await source.RequireAsync("stop"); // Anschlüsse frei; die Daten der Quelle bleiben liegen

        var target = source.CloneAsTarget("restored", "172.31.203");
        await target.DownAsync();
        var name = BackupTests.Backups(folder).Single();
        var restore = await target.OpsAsync(environment, "restore", name, "--confirm");
        if (restore.Code != 0) throw new InvalidOperationException(restore.Output);
        // Wie im Handbuch: Nach der Wiederherstellung startet der Befehl, der auch aktualisiert.
        var start = await target.OpsAsync(null, "update");
        if (start.Code != 0) throw new InvalidOperationException(start.Output);
        return new()
        {
            Source = source, Target = target, Folder = folder, Name = name, Environment = environment,
            OldSession = oldSession, OldResetLink = link, TwoFactorKey = key, UsedWindow = used,
            Browser = browser, AuditCount = audit,
        };
    }

    private static async Task EventuallyAsync(Stack stack, string sql, string expected)
    {
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (await DatabaseTests.AdminSqlAsync(stack, sql) != expected)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(sql);
            await Task.Delay(2000);
        }
    }

    [After(TestSession)]
    public static async Task CleanUpAsync()
    {
        if (!Shared.IsValueCreated || !Shared.Value.IsCompletedSuccessfully) return;
        var world = await Shared.Value;
        await world.Browser.DisposeAsync();
        world.OldSession.Dispose();
        await world.Target.DisposeAsync();
        await world.Source.DisposeAsync();
    }
}

[NotInParallel]
public class RestoreTests
{
    // Was nach dem Start versendet würde, liegt im Postfach, auch wenn dieser Test erst später läuft.
    [Test]
    public async Task StoredMails_AreNotSentAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();

        var arrived = await world.Target.Mail.ReceivesAsync(RestoredWorld.OpenAddress, TimeSpan.FromSeconds(45));
        var check = await world.Target.DeliveryAsync("delivery-check");

        await Assert.That(arrived).IsFalse();
        await Assert.That(check.Code).IsEqualTo(0);
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target,
            "SELECT (SELECT count(*) FROM wolverine_dead_letters) + (SELECT count(*) FROM wolverine_incoming_envelopes "
            + "WHERE status <> 'Handled') + (SELECT count(*) FROM \"FailedRegistrations\")")).IsEqualTo("0");
    }

    [Test]
    public async Task OldSession_IsNotSignedInAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();

        var me = await world.OldSession.GetAsync("/api/auth/me");

        await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    // Ein gerade erst ausgestelltes Cookie ist der ungünstigste Fall: Identity prüft es erst nach dem Intervall.
    [Test]
    public async Task SessionSignedInJustBeforeTheRestore_IsNotAccepted()
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        var target = source.CloneAsTarget("fresh", "172.31.207");
        var address = Visitor.NewAddress();
        using var visitor = new Visitor(source);
        await visitor.CreateAccountAsync(address);
        try
        {
            await target.DownAsync();
            await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
            var name = BackupTests.Backups(folder).Single();
            await Assert.That((await target.OpsAsync(environment, "restore", name, "--confirm")).Code).IsEqualTo(0);
            (await visitor.SignInAsync(address)).EnsureSuccessStatusCode(); // an der noch laufenden Quelle
            var signedIn = DateTime.UtcNow;
            await source.RequireAsync("stop", "web", "api", "mail", "crl", "plainmail", "revokedmail");
            await target.UpAsync();

            var me = await visitor.GetAsync("/api/auth/me");

            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(DateTime.UtcNow - signedIn).IsGreaterThan(TimeSpan.FromSeconds(60));
        }
        finally
        {
            await target.DisposeAsync();
            await source.UpAsync(); // der gemeinsame Betrieb für die übrigen Tests
        }
    }

    [Test]
    public async Task OldResetLink_IsRejectedAfterTheRestore()
    {
        var world = await RestoredWorld.GetAsync();
        using var visitor = new Visitor(world.Target);

        var reset = await visitor.PostAsync("/api/auth/reset-password", new
        {
            accountId = world.OldResetLink.AccountId, token = world.OldResetLink.Token, password = "ein-anderes-passwort",
        });

        await Assert.That(reset.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task SignIn_WithTheSameSecondFactor_Works()
    {
        var world = await RestoredWorld.GetAsync();
        using var visitor = new Visitor(world.Target);

        var first = await Visitor.JsonAsync(await visitor.SignInAsync(RestoredWorld.Address));
        var next = Math.Max(world.UsedWindow + 1, App.Specs.Support.Totp.Window());
        while (next > App.Specs.Support.Totp.Window() + 1) await Task.Delay(1000);
        var second = await visitor.PostAsync("/api/auth/login/two-factor",
            new { code = App.Specs.Support.Totp.CodeAt(world.TwoFactorKey, next) });

        await Assert.That(first.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task SignIn_WithThePasskey_Works()
    {
        var world = await RestoredWorld.GetAsync();
        var page = world.Browser.Page;
        await world.Browser.Context.ClearCookiesAsync();

        await page.GotoAsync("/login");
        await BrowserSession.Button(page, "Mit Passkey anmelden").ClickAsync();

        await Microsoft.Playwright.Assertions.Expect(BrowserSession.Button(page, "Abmelden")).ToBeVisibleAsync();
    }

    [Test]
    public async Task RestoredRights_AreRestricted()
    {
        var world = await RestoredWorld.GetAsync();
        var (user, password) = await DatabaseTests.ApiAccountAsync(world.Target);

        foreach (var sql in new[] { "CREATE TABLE boese(a int)", "UPDATE \"AdminAudit\" SET \"Action\"='weg'",
            "DELETE FROM \"AdminAudit\"", "SELECT * FROM \"__EFMigrationsHistory\"" })
        {
            var result = await DatabaseTests.SqlAsync(world.Target, user, password, sql);
            await Assert.That(result.Output).Contains("permission denied");
        }
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, "SELECT count(*) FROM \"AdminAudit\""))
            .IsEqualTo(world.AuditCount);
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, "SELECT to_regclass('public.app_restore') IS NULL"))
            .IsEqualTo("t");
        var logs = (await world.Target.ComposeAsync(["logs", "--no-color", "api"])).Output;
        await Assert.That(logs).DoesNotContain("permission denied");
        // Und das Ziel lässt sich selbst wieder sichern.
        var folder = SharedFolder.Create("app-backups-");
        await Assert.That((await world.Target.OpsAsync(new Dictionary<string, string> { ["BACKUP_DIR"] = folder }, "backup")).Code)
            .IsEqualTo(0);
    }

    [Test]
    public async Task TargetWithData_IsRejected_AndUnchanged()
    {
        var world = await RestoredWorld.GetAsync();
        const string state = "SELECT (SELECT count(*) FROM \"AspNetUsers\") || '/' || "
            + "(SELECT string_agg(\"SecurityStamp\", ',' ORDER BY \"Id\") FROM \"AspNetUsers\")";
        var before = await DatabaseTests.AdminSqlAsync(world.Target, state);

        var result = await world.Target.OpsAsync(world.Environment, "restore", world.Name, "--confirm");

        await Assert.That(result.Code).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("nicht leer");
        await Assert.That(await DatabaseTests.AdminSqlAsync(world.Target, state)).IsEqualTo(before);
    }
}

[NotInParallel]
public class AbortedRestoreTests
{
    private static async Task<(Stack Target, Dictionary<string, string> Environment, string Name)> ArrangeAsync(
        string suffix, string subnet, bool broken)
    {
        var (source, folder, environment) = await BackupTests.ArrangeAsync();
        await Assert.That((await source.OpsAsync(environment, "backup")).Code).IsEqualTo(0);
        var name = BackupTests.Backups(folder).Single();
        if (broken)
        {
            await Task.Delay(1100);
            // Gültig signiert und entschlüsselbar, aber kein Datenbankabzug: scheitert erst nach Beginn.
            name = await CraftedBackup.CreateAsync(folder, name, TimeSpan.Zero, brokenDatabase: true);
        }
        var target = source.CloneAsTarget(suffix, subnet);
        await target.DownAsync();
        return (target, environment, name);
    }

    [Test]
    public async Task AbortedRestore_KeepsTheApplicationStopped()
    {
        var (target, environment, name) = await ArrangeAsync("abort", "172.31.204", broken: true);
        try
        {
            var restore = await target.OpsAsync(environment, "restore", name, "--confirm");
            var up = await target.ComposeAsync(["up", "-d", "--wait", "api"]);

            await Assert.That(restore.Code).IsNotEqualTo(0);
            await Assert.That(up.Code).IsNotEqualTo(0);
            var logs = (await target.ComposeAsync(["logs", "--no-color", "migrate"])).Output;
            await Assert.That(logs).Contains("Wiederherstellung ist unvollständig");
            // Ein zweiter Versuch in dasselbe Ziel wird abgelehnt.
            var again = await target.OpsAsync(environment, "restore", name, "--confirm");
            await Assert.That(again.Output).Contains("nicht leer");
        }
        finally { await target.DisposeAsync(); }
    }

    // Auch ohne den Schemaschritt nimmt die API keinen noch nicht zurückgesetzten Stand an.
    [Test]
    public async Task PendingRestore_KeepsTheApiStopped_WithoutTheSchemaStep()
    {
        var (target, environment, name) = await ArrangeAsync("pending", "172.31.205", broken: false);
        try
        {
            await Assert.That((await target.OpsAsync(environment, "restore", name, "--confirm")).Code).IsEqualTo(0);
            // Wie ein Schemaschritt, der während der Wartezeit abbricht: Die Rechte sind schon vergeben, zurückgesetzt
            // ist noch nichts. Ohne diese Rechte startete die API ohnehin nicht.
            await DatabaseTests.AdminSqlAsync(target, "GRANT USAGE ON SCHEMA public TO app_api; "
                + "GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO app_api; "
                + "GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO app_api");

            var up = await target.ComposeAsync(["up", "-d", "--wait", "--wait-timeout", "60", "--no-deps", "api"]);

            await Assert.That(up.Code).IsNotEqualTo(0);
            var logs = (await target.ComposeAsync(["logs", "--no-color", "api"])).Output;
            await Assert.That(logs).Contains("Eine Wiederherstellung ist nicht abgeschlossen");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    public async Task TargetWithDatabaseContentOnly_IsRejected()
    {
        var (target, environment, name) = await ArrangeAsync("dbonly", "172.31.208", broken: false);
        try
        {
            await target.RequireAsync("up", "-d", "--wait", "db");
            await DatabaseTests.AdminSqlAsync(target, "CREATE TABLE vorhanden(a int)");

            var result = await target.OpsAsync(environment, "restore", name, "--confirm");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("nicht leer");
            await Assert.That(await RestoreRejectionTests.TargetStateAsync(target)).IsEqualTo("1/0");
        }
        finally { await target.DisposeAsync(); }
    }

    [Test]
    public async Task TargetWithKeysOnly_IsRejected()
    {
        var (target, environment, name) = await ArrangeAsync("keys", "172.31.206", broken: false);
        try
        {
            await target.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", "api",
                "-c", "echo vorhanden > /var/lib/app/keys/key-vorhanden.xml");

            var result = await target.OpsAsync(environment, "restore", name, "--confirm");

            await Assert.That(result.Code).IsNotEqualTo(0);
            await Assert.That(result.Output).Contains("enthält schon Schlüssel");
            await Assert.That(await RestoreRejectionTests.TargetStateAsync(target)).IsEqualTo("0/1");
        }
        finally { await target.DisposeAsync(); }
    }
}
