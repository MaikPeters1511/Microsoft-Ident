using System.Net;
using System.Net.Sockets;
using System.Text;
using App.Specs.Support;

namespace App.Deployment.Tests;

[NotInParallel]
public class StackTests
{
    [Test]
    public async Task Start_AccountCanBeCreatedConfirmedAndSignedIn()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        foreach (var path in new[] { "/", "/profile" })
        {
            var page = await visitor.GetAsync(path);
            await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await page.Content.ReadAsStringAsync()).Contains("<app-root");
        }
        var address = Visitor.NewAddress();

        await visitor.CreateAccountAsync(address);
        var signIn = await visitor.SignInAsync(address);

        await Assert.That(signIn.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        var me = await Visitor.JsonAsync(await visitor.GetAsync("/api/auth/me"));
        await Assert.That(me.GetProperty("email").GetString()).IsEqualTo(address);
    }

    [Test]
    public async Task OnlyTheEntryIsReachable()
    {
        var stack = await Stack.GetAsync();
        foreach (var service in new[] { "db", "api", "migrate" })
        {
            var published = await Docker.RunAsync(["inspect", "-f",
                "{{range $port, $bindings := .NetworkSettings.Ports}}{{range $bindings}}{{$port}}->{{.HostPort}} {{end}}{{end}}",
                await stack.ContainerAsync(service)]);
            await Assert.That(published.Output.Trim()).IsEqualTo("");
        }

        using var visitor = new Visitor(stack);
        foreach (var path in new[] { "/health", "/alive" })
        {
            var body = await (await visitor.GetAsync(path)).Content.ReadAsStringAsync();
            await Assert.That(body).DoesNotContain("Healthy");
            await Assert.That(body).Contains("<app-root");
        }
    }

    [Test]
    public async Task PlainRequest_IsRedirected()
    {
        var stack = await Stack.GetAsync();

        var answer = await RawAsync(stack.HttpPort, "GET /login?x=1 HTTP/1.1\r\nHost: app.test\r\nConnection: close\r\n\r\n");
        var foreign = await RawAsync(stack.HttpPort, "GET / HTTP/1.1\r\nHost: fremd.example\r\nConnection: close\r\n\r\n");

        await Assert.That(answer).StartsWith("HTTP/1.1 301");
        await Assert.That(answer).Contains($"Location: {stack.PublicUrl}/login?x=1\r\n");
        await Assert.That(foreign).IsEqualTo("");
        // Ältere Protokolle: belegt an der wirksamen Einstellung, weil heutige Clients sie nicht mehr anbieten.
        var configuration = await stack.RequireAsync("exec", "-T", "web", "cat", "/etc/nginx/conf.d/default.conf");
        await Assert.That(configuration).Contains("ssl_protocols TLSv1.2 TLSv1.3;");
    }

    internal static async Task<string> RawAsync(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await reader.ReadToEndAsync(deadline.Token);
    }

    [Test]
    public async Task AccountWithTwoFactor_SurvivesNewContainers()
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

        await stack.UpAsync("--force-recreate");

        using var later = new Visitor(stack);
        var first = await Visitor.JsonAsync(await later.SignInAsync(address));
        await Assert.That(first.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        // Jeder Code gilt nur einmal: ein Fenster nach dem der Einrichtung.
        var next = Math.Max(used + 1, Totp.Window());
        var second = await later.PostAsync("/api/auth/login/two-factor", new { code = Totp.CodeAt(key, next) });
        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    public async Task SchemaIsApplied_BeforeTheApiStarts()
    {
        var stack = await Stack.GetAsync();
        var migrate = await InspectAsync(await stack.ContainerAsync("migrate"), "{{.State.ExitCode}} {{.State.FinishedAt}}");
        var apiStarted = await InspectAsync(await stack.ContainerAsync("api"), "{{.State.StartedAt}}");

        await Assert.That(migrate.Split(' ')[0]).IsEqualTo("0");
        await Assert.That(DateTimeOffset.Parse(apiStarted))
            .IsGreaterThanOrEqualTo(DateTimeOffset.Parse(migrate.Split(' ')[1]));
        // Die Passkey-Tabelle gibt es nur mit dem Modell der Identity-Schemaversion 3.
        var table = await stack.RequireAsync("exec", "-T", "db", "psql", "-U", "postgres", "-d", "appdb", "-tAc",
            "SELECT to_regclass('\"AspNetUserPasskeys\"') IS NOT NULL");
        await Assert.That(table.Trim()).IsEqualTo("t");
        var again = await stack.ComposeAsync(["run", "--rm", "--no-deps", "-T", "migrate"]);
        await Assert.That(again.Code).IsEqualTo(0);
        await Assert.That(again.Output).Contains("Schema ist aktuell.");
    }

    private static async Task<string> InspectAsync(string container, string format) =>
        (await Docker.RunAsync(["inspect", "-f", format, container])).Output.Trim();

    [Test]
    public async Task FailedSchemaStep_KeepsTheApiStopped()
    {
        await Stack.GetAsync(); // die Images sind gebaut
        var stack = Stack.Separate("fail", "172.31.198");
        const string wrong = "falsches-datenbank-passwort";
        stack.Write("secrets/ConnectionStrings__migrate", Stack.ConnectionString("app_owner", wrong));
        try
        {
            await stack.DownAsync();

            var up = await stack.ComposeAsync(["up", "-d", "--wait", "api"]);

            await Assert.That(up.Code).IsNotEqualTo(0);
            var state = await InspectAsync(await stack.ContainerAsync("api"), "{{.State.Status}} {{.State.StartedAt}}");
            await Assert.That(state).StartsWith("created ");
            var logs = (await stack.ComposeAsync(["logs", "--no-color", "migrate"])).Output;
            await Assert.That(logs).Contains("Schema konnte nicht aktualisiert werden");
            await Assert.That(logs + up.Output).DoesNotContain(wrong);
            foreach (var password in new[] { stack.DatabasePassword, stack.OwnerPassword, stack.ApiPassword,
                stack.BackupPassword })
                await Assert.That(logs + up.Output).DoesNotContain(password);
        }
        finally { await stack.DisposeAsync(); }
    }

    [Test]
    public async Task SpoofedVisitorAddress_DoesNotLiftTheLimit()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        var body = new { email = "keine-adresse" };
        var status = HttpStatusCode.Accepted;
        for (var i = 0; i < 25 && status != HttpStatusCode.TooManyRequests; i++)
            status = (await visitor.PostOnceAsync("/api/auth/forgot-password", body)).StatusCode;
        await Assert.That(status).IsEqualTo(HttpStatusCode.TooManyRequests);

        for (var i = 1; i <= 5; i++)
        {
            var spoofed = await visitor.PostOnceAsync("/api/auth/forgot-password", body, new Dictionary<string, string>
            {
                ["X-Forwarded-For"] = $"203.0.113.{i}", ["Forwarded"] = $"for=203.0.113.{i}",
            });
            await Assert.That(spoofed.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
        }
    }

    [Test]
    public async Task StoppedDatabase_MakesTheApiNotReady()
    {
        var stack = await Stack.GetAsync();
        // Aus dem Eingang heraus, wie eine interne Überwachung: Er erreicht den Anschluss, leitet ihn aber nicht weiter.
        Task<CommandResult> Probe(string path) => stack.ComposeAsync(
            ["exec", "-T", "web", "wget", "-S", "-O", "-", "--header", $"Host: {Stack.Host}", $"http://api:8081{path}"]);
        await Assert.That((await Probe("/health")).Output).Contains("200 OK");
        try
        {
            await stack.RequireAsync("stop", "db");

            var command = await stack.ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", "healthcheck"]);
            var health = await Probe("/health");
            var alive = await Probe("/alive");

            await Assert.That(command.Code).IsEqualTo(1);
            await Assert.That(health.Output).Contains("503");
            await Assert.That(alive.Output).Contains("200 OK").And.Contains("Healthy");
            await Assert.That(health.Output).DoesNotContain("Npgsql").And.DoesNotContain("Password");
        }
        finally { await stack.UpAsync(); }
    }
}
