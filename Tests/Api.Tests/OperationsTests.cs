using System.Net;
using System.Net.Sockets;
using System.Text;
using App.Api.Operations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace App.Api.Tests;

public class OperationsTests
{
    private const string Unreachable =
        "Host=127.0.0.1;Port=1;Database=appdb;Username=postgres;Password=sehr-geheim;Timeout=1;SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt";

    private static WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseProductionSettings().UseSetting("ConnectionStrings:appdb", Unreachable)
                .UseSetting("Health:Port", "8081");
            SimulatedConnection.Add(builder);
        });

    private static async Task<(HttpStatusCode Status, string Body)> GetAsync(
        HttpClient client, string path, int port, string? host = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(SimulatedConnection.PortHeader, port.ToString());
        if (host is not null) request.Headers.Host = host;
        var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new() { BaseAddress = new Uri("https://app.intern.example"), AllowAutoRedirect = false });

    [Test]
    public async Task HealthPort_SeparatesAliveFromReady_WithoutDetails()
    {
        await using var factory = Factory();
        using var client = Client(factory);

        await Assert.That(await GetAsync(client, "/alive", 8081)).IsEqualTo((HttpStatusCode.OK, "Healthy"));
        await Assert.That(await GetAsync(client, "/health", 8081))
            .IsEqualTo((HttpStatusCode.ServiceUnavailable, "Unhealthy"));
        await Assert.That((await GetAsync(client, "/api/auth/antiforgery", 8081)).Status)
            .IsEqualTo(HttpStatusCode.NotFound);
    }

    // Maßgeblich ist der Anschluss. Den Host-Header bestimmt, wer anfragt.
    [Test]
    [Arguments("/health", null)]
    [Arguments("/alive", null)]
    [Arguments("/health", "app.intern.example:8081")]
    public async Task OnTheApplicationPort_ThereIsNoHealthEndpoint(string path, string? host)
    {
        await using var factory = Factory();
        using var client = Client(factory);

        var (status, body) = await GetAsync(client, path, 8080, host);

        await Assert.That(status).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(body).DoesNotContain("Healthy");
    }

    private static IConfiguration Settings(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Test]
    public async Task Migration_WithoutDatabase_FailsWithoutRevealingThePassword()
    {
        var output = new StringWriter();

        var code = await Commands.MigrateAsync(Settings(("ConnectionStrings:appdb", Unreachable)), output);

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output.ToString()).Contains("Schema konnte nicht aktualisiert werden");
        await Assert.That(output.ToString()).DoesNotContain("sehr-geheim");
    }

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

    [Test]
    public async Task Migrate_RejectsAnInvalidBackupRole()
    {
        var output = new StringWriter();

        var code = await Commands.MigrateAsync(Settings(
            ("ConnectionStrings:appdb", Unreachable), ("Database:BackupRole", "boese; DROP TABLE x")), output);

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output.ToString()).Contains("Database:BackupRole");
    }

    [Test]
    [Arguments("200 OK", 0)]
    [Arguments("503 Service Unavailable", 1)]
    public async Task HealthCommand_ReportsTheAnswer_AndNamesThePublicHost(string answer, int expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var request = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync();
            var stream = connection.GetStream();
            var buffer = new byte[4096];
            var text = new StringBuilder();
            while (!text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                text.Append(Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer)));
            await stream.WriteAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {answer}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            return text.ToString();
        });

        var code = await Commands.CheckAsync(Settings(
            ("Health:Port", port.ToString()), ("App:PublicUrl", "https://app.intern.example:8443")));

        await Assert.That(code).IsEqualTo(expected);
        await Assert.That(await request).Contains("GET /health").And.Contains("Host: app.intern.example\r\n");
    }

    [Test]
    public async Task HealthCommand_WithoutServer_Fails()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        await Assert.That(await Commands.CheckAsync(Settings(("Health:Port", port.ToString())))).IsEqualTo(1);
    }
}
