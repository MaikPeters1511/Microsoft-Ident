using System.Data.Common;
using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class DatabaseTests
{
    /// <summary>SQL über das Netz mit TLS, mit den Zugangsdaten eines Kontos der Zusammenstellung.</summary>
    internal static Task<CommandResult> SqlAsync(Stack stack, string user, string password, string sql, string ssl = "require") =>
        stack.ComposeAsync(["exec", "-T", "-e", $"PGPASSWORD={password}", "db", "psql",
            $"host=db dbname=appdb user={user} sslmode={ssl}", "-v", "ON_ERROR_STOP=1", "-tAc", sql]);

    /// <summary>Die Zugangsdaten, die die laufende API tatsächlich benutzt, gelesen aus ihrem Container.</summary>
    internal static async Task<(string User, string Password)> ApiAccountAsync(Stack stack)
    {
        var settings = new DbConnectionStringBuilder
        {
            ConnectionString = await stack.RequireAsync("exec", "-T", "api", "cat", "/run/secrets/ConnectionStrings__appdb"),
        };
        return ((string)settings["Username"], (string)settings["Password"]);
    }

    internal static async Task<string> AdminSqlAsync(Stack stack, string sql) => (await stack.RequireAsync(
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

        var (user, password) = await ApiAccountAsync(stack);

        var result = await SqlAsync(stack, user, password, sql);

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
        var (user, password) = await ApiAccountAsync(stack);
        var insert = await SqlAsync(stack, user, password,
            "INSERT INTO \"AdminAudit\"(\"TargetId\",\"Action\",\"At\") VALUES ('test','Test',now()) RETURNING \"Id\"");
        await Assert.That(insert.Code).IsEqualTo(0);
        var before = await AdminSqlAsync(stack, "SELECT count(*) FROM \"AdminAudit\"");

        foreach (var sql in new[] { "UPDATE \"AdminAudit\" SET \"Action\"='weg'", "DELETE FROM \"AdminAudit\"",
            "TRUNCATE \"AdminAudit\"" })
        {
            var result = await SqlAsync(stack, user, password, sql);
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
            // Auch der Inhalt der bereitgestellten Dateien, etwa die Verbindungszeichenfolge.
            var files = await stack.RequireAsync("run", "--rm", "--no-deps", "-T", "--entrypoint", "sh", service,
                "-c", "cat /run/secrets/*");
            await Assert.That(files).Contains("Username=app_");
            await Assert.That(files).DoesNotContain(stack.DatabasePassword);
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
            ("app_backup", stack.BackupPassword), ("postgres", stack.DatabasePassword) })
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
