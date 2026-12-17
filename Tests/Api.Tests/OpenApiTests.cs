using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace App.Api.Tests;

public class OpenApiTests
{
    private const string Actions = "204,400,401,403,404,409";

    private static readonly string[] Contract =
    [
        "GET /api/auth/antiforgery 204,429",
        "POST /api/auth/register 202,400,429",
        "POST /api/auth/confirm-email 204,400,429",
        "POST /api/auth/resend-confirmation 202,400,429",
        "POST /api/auth/login 200,204,400,401,429",
        "POST /api/auth/login/two-factor 204,400,401,429",
        "POST /api/auth/login/recovery-code 204,400,401,429",
        "POST /api/auth/logout 204,400,401",
        "POST /api/auth/sign-out-everywhere 204,400,401,429",
        "POST /api/account/deletion 204,400,401,403,409,429",
        "GET /api/account/export 200,401,403,404,429",
        "POST /api/account/deletion/cancel 204,400,429",
        "GET /api/auth/me 200,401",
        "POST /api/auth/forgot-password 202,400,429",
        "POST /api/auth/reset-password 204,400,429",
        "POST /api/auth/change-password 204,400,401,429",
        "GET /api/profile 200,401",
        "PUT /api/profile/display-name 204,400,401",
        "PUT /api/profile/preferences 204,400,401",
        "GET /api/auth/two-factor 200,401",
        "POST /api/auth/two-factor/setup 200,400,401,403,409,429",
        "POST /api/auth/two-factor/enable 200,400,401,403,429",
        "POST /api/auth/two-factor/disable 204,400,401,403,409,429",
        "POST /api/auth/two-factor/recovery-codes 200,400,401,403,409,429",
        "POST /api/auth/passkeys/request-options 200,400,429",
        "POST /api/auth/passkeys/sign-in 204,400,401,429",
        "GET /api/auth/passkeys 200,401",
        "PUT /api/auth/passkeys/{id} 204,400,401,404",
        "POST /api/auth/passkeys/creation-options 200,400,401,403,409",
        "POST /api/auth/passkeys/register 204,400,401,403,409",
        "DELETE /api/auth/passkeys/{id} 204,400,401,403,404,409",
        "POST /api/admin/users/search 200,400,401,403",
        "GET /api/admin/users/{id} 200,401,403,404",
        $"PUT /api/admin/users/{{id}}/administrator {Actions}",
        $"DELETE /api/admin/users/{{id}}/administrator {Actions}",
        $"POST /api/admin/users/{{id}}/block {Actions}",
        $"POST /api/admin/users/{{id}}/unblock {Actions}",
        $"POST /api/admin/users/{{id}}/reset-two-factor {Actions}",
        $"POST /api/admin/users/{{id}}/resend-confirmation {Actions}",
    ];

    private static WebApplicationFactory<Program> Factory(string environment) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            if (environment == "Production") builder.UseProductionSettings();
            else builder.UseEnvironment(environment)
                .UseSetting("App:PublicUrl", "https://app.test").UseSetting("Passkeys:ServerDomain", "app.test")
                .UseSetting("DataProtection:KeysPath", Path.Combine(Path.GetTempPath(), "app-tests-keys"));
        });

    private static async Task<List<(string Method, string Path, JsonElement Operation)>> OperationsAsync()
    {
        await using var factory = Factory("Development");
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        return [.. document.RootElement.GetProperty("paths").EnumerateObject().SelectMany(path =>
            path.Value.EnumerateObject().Select(op => (op.Name.ToUpperInvariant(), path.Name, op.Value.Clone())))];
    }

    [Test]
    public async Task Document_DescribesEveryEndpoint_WithItsResponses()
    {
        var actual = (await OperationsAsync()).Select(o => $"{o.Method} {o.Path} " +
            string.Join(",", o.Operation.GetProperty("responses").EnumerateObject().Select(r => r.Name).Order()));

        await Assert.That(string.Join("\n", actual.Order())).IsEqualTo(string.Join("\n", Contract.Order()));
    }

    [Test]
    public async Task EveryOperation_HasASummary_AndNamesItsProtection()
    {
        var findings = new List<string>();
        foreach (var (method, path, operation) in await OperationsAsync())
        {
            if (!operation.TryGetProperty("summary", out var summary) || string.IsNullOrWhiteSpace(summary.GetString()))
                findings.Add($"{method} {path}: keine Beschreibung");
            var needsSession = operation.GetProperty("responses").TryGetProperty("401", out _)
                && !path.Contains("login") && !path.EndsWith("/sign-in", StringComparison.Ordinal);
            if (needsSession != operation.TryGetProperty("security", out _))
                findings.Add($"{method} {path}: Angabe zur Sitzung stimmt nicht");
            var hasToken = operation.TryGetProperty("parameters", out var parameters)
                && parameters.EnumerateArray().Any(p => p.GetProperty("name").GetString() == "X-XSRF-TOKEN");
            if ((method != "GET") != hasToken) findings.Add($"{method} {path}: Antiforgery-Angabe stimmt nicht");
        }

        await Assert.That(string.Join(" | ", findings)).IsEqualTo("");
    }

    [Test]
    public async Task OutsideDevelopment_TheDocumentIsNotServed()
    {
        await using var factory = Factory("Production");
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/openapi/v1.json");

        await Assert.That(response.StatusCode).IsNotEqualTo(HttpStatusCode.OK);
    }
}
