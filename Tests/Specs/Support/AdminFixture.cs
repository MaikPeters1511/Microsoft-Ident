using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting.Testing;

namespace App.Specs.Support;

/// <summary>Ein Konto mit eigenem Client und Passkey, also mit starker Anmeldung.</summary>
public sealed class Actor : IDisposable
{
    private const string Origin = "https://localhost:4200";

    public ApiClient Api { get; } = new();
    public SoftwareAuthenticator Device { get; } = new();
    public string Address { get; }
    public string Id { get; set; } = "";

    public Actor(string? address = null) => Address = address ?? AccountFixture.NewAddress();

    public async Task SignInWithPasswordAsync() => (await Api.PostAsync("/api/auth/login",
        new { email = Address, password = AccountFixture.Password })).EnsureSuccessStatusCode();

    public async Task AddPasskeyAsync()
    {
        var options = await Api.PostAsync("/api/auth/passkeys/creation-options", new { });
        options.EnsureSuccessStatusCode();
        var credentialJson = Device.Create(await options.Content.ReadAsStringAsync(), Origin);
        (await Api.PostAsync("/api/auth/passkeys/register", new { credentialJson })).EnsureSuccessStatusCode();
    }

    public async Task<HttpResponseMessage> TryPasskeySignInAsync()
    {
        var options = await Api.PostAsync("/api/auth/passkeys/request-options", new { });
        options.EnsureSuccessStatusCode();
        var credentialJson = Device.Get(await options.Content.ReadAsStringAsync(), Origin, "localhost");
        return await Api.PostAsync("/api/auth/passkeys/sign-in", new { credentialJson });
    }

    /// <summary>
    /// Wie die Oberfläche nach einer beendeten Sitzung: erst verwerfen, dann neu anmelden. Fiele die fällige
    /// Sitzungsprüfung sonst in den Anmeldevorgang, löschte Identity auch das Cookie des Passkey-Vorgangs.
    /// </summary>
    public async Task SignInAfterRevocationAsync()
    {
        (await Api.PostAsync("/api/auth/logout", new { })).Dispose(); // 204 oder 401, beides verwirft die Sitzung
        await SignInStronglyAsync();
    }

    public async Task SignInStronglyAsync() => (await TryPasskeySignInAsync()).EnsureSuccessStatusCode();

    /// <summary>Bestätigtes Konto, Passkey, anschließend damit angemeldet.</summary>
    public async Task SetUpAsync()
    {
        await AccountFixture.CreateConfirmedAsync(Api, Address);
        await SignInWithPasswordAsync();
        await AddPasskeyAsync();
        (await Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await SignInStronglyAsync();
    }

    public void Dispose()
    {
        Api.Dispose();
        Device.Dispose();
    }
}

public static class AdminFixture
{
    public const string InitialAddress = "spec-admin@example.test";

    private static readonly Lazy<Task<Actor>> Initial = new(CreateInitialAsync);
    private static readonly SemaphoreSlim Gate = new(1, 1); // Scenarios laufen parallel

    public static Task<Actor> InitialAsync() => Initial.Value;

    private static async Task<Actor> CreateInitialAsync()
    {
        var actor = new Actor(InitialAddress);
        await actor.SetUpAsync(); // bestätigt, mit Passkey; noch ohne Rolle
        await ExclusiveAppHost.RestartApiAsync(await AppUnderTest.GetAsync());
        await WaitForAdministratorRoleAsync(actor);
        actor.Id = await IdOfAsync(actor.Api, InitialAddress);
        return actor;
    }

    // Aspire kann nach dem Neustart noch den alten Zustand melden. Maßgeblich ist die beobachtbare Wirkung.
    private static async Task WaitForAdministratorRoleAsync(Actor actor)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        string last = "";
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var response = await actor.Api.GetAsync("/api/auth/me");
                last = $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}";
                if (last.Contains("Administrator", StringComparison.Ordinal))
                {
                    await actor.SignInAfterRevocationAsync(); // die Vergabe beendet frühere Sitzungen
                    return;
                }
                // Die Vergabe hat die Sitzung beendet: neu anmelden und erneut nachsehen.
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) await actor.SignInAfterRevocationAsync();
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                last = exception.Message; // die API startet gerade
            }
            await Task.Delay(500);
        }
        throw new TimeoutException($"Nach dem Neustart wurde kein erster Administrator vergeben. Zuletzt: {last}");
    }

    public static async Task<string> IdOfAsync(ApiClient admin, string address)
    {
        var response = await admin.PostAsync("/api/admin/users/search", new { search = address, page = 1 });
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        return page.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("email").GetString() == address).GetProperty("id").GetString()!;
    }

    /// <summary>Führt eine Aktion als erster Administrator mit frischer Anmeldung aus.</summary>
    public static async Task<T> AsInitialAsync<T>(Func<Actor, Task<T>> action)
    {
        var initial = await InitialAsync();
        await Gate.WaitAsync();
        try
        {
            await initial.SignInStronglyAsync();
            return await action(initial);
        }
        finally { Gate.Release(); }
    }

    public static async Task<Actor> NewAdministratorAsync()
    {
        var actor = new Actor();
        await actor.SetUpAsync();
        await AsInitialAsync(async initial =>
        {
            actor.Id = await IdOfAsync(initial.Api, actor.Address);
            (await initial.Api.PutAsync($"/api/admin/users/{actor.Id}/administrator", new { }))
                .EnsureSuccessStatusCode();
            return true;
        });
        await actor.SignInAfterRevocationAsync(); // die Beförderung beendet alle Sitzungen
        return actor;
    }

    public static async Task<string> SecurityStampAsync(string accountId)
    {
        var app = await AppUnderTest.GetAsync();
        await using var connection = new Npgsql.NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            """SELECT "SecurityStamp" FROM "AspNetUsers" WHERE "Id" = @id""", connection);
        command.Parameters.AddWithValue("id", accountId);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Protokolleinträge direkt aus der Datenbank; es gibt dafür bewusst keinen Endpoint.</summary>
    public static async Task<List<(string? ActorId, string Action)>> AuditAsync(string targetId)
    {
        var app = await AppUnderTest.GetAsync();
        await using var connection = new Npgsql.NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            """SELECT "ActorId", "Action" FROM "AdminAudit" WHERE "TargetId" = @target ORDER BY "Id" """, connection);
        command.Parameters.AddWithValue("target", targetId);
        await using var reader = await command.ExecuteReaderAsync();
        var entries = new List<(string?, string)>();
        while (await reader.ReadAsync())
            entries.Add((reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetString(1)));
        return entries;
    }
}
