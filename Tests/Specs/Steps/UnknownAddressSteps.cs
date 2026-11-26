using System.Net;
using System.Security.Cryptography;
using System.Text;
using App.Infrastructure.Identity;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class UnknownAddressSteps
{
    private string _address = "";
    private readonly List<HttpStatusCode> _statuses = [];
    private string _old = "", _recent = "";

    private static string KeyOf(string address) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address.ToUpperInvariant())));

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var app = await AppUnderTest.GetAsync();
        var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<(int Failures, DateTimeOffset? LockedUntil)?> StateAsync(string key)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """SELECT "Failures", "LockedUntil" FROM "UnknownSignIns" WHERE "Key" = @key""", connection);
        command.Parameters.AddWithValue("key", key);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? (reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1))
            : null;
    }

    private static async Task<HttpStatusCode> WrongPasswordAsync(ApiClient client, string address) =>
        (await client.PostAsync("/api/auth/login", new { email = address, password = "falsches-passwort" })).StatusCode;

    [Given("eine Adresse ohne Konto")]
    public void GivenUnknownAddress() => _address = AccountFixture.NewAddress();

    [When("15 falsche Passwörter gleichzeitig für diese Adresse eingehen")]
    public async Task WhenManyAtOnce()
    {
        // Die Zeile anlegen und festhalten, bis alle Anfragen davor warten, dann gemeinsam loslassen. Nur gleichzeitig
        // abgeschickte Anfragen überschneiden sich nicht verlässlich; ohne Sperre bliebe das Scenario oft grün.
        var key = KeyOf(_address);
        await using var connection = await OpenAsync();
        await ExecuteAsync(connection,
            """INSERT INTO "UnknownSignIns" ("Key", "Failures", "LastAttemptAt") VALUES (@key, 0, now())""", key);
        await using var holder = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, """SELECT 1 FROM "UnknownSignIns" WHERE "Key" = @key FOR UPDATE""", key);

        var clients = Enumerable.Range(0, 15).Select(_ => new ApiClient()).ToList();
        var attempts = clients.Select(c => WrongPasswordAsync(c, _address)).ToList();
        await Task.Delay(TimeSpan.FromSeconds(2));
        await holder.RollbackAsync();
        _statuses.AddRange(await Task.WhenAll(attempts));
        clients.ForEach(c => c.Dispose());
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, string key)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync();
    }

    [Then("wird jede dieser Anmeldungen abgelehnt")]
    public async Task ThenAllDenied()
    {
        await Assert.That(_statuses.Count).IsEqualTo(15);
        await Assert.That(_statuses.All(s => s == HttpStatusCode.Unauthorized)).IsTrue();
    }

    // Fünf Versuche gezählt, dann gesperrt: Mit dem Beginn der Sperre steht der Zähler wie bei Konten auf 0.
    [Then("für die Adresse gilt wie bei einem Konto die Sperre")]
    public async Task ThenLocked()
    {
        var state = await StateAsync(KeyOf(_address));
        await Assert.That(state).IsNotNull();
        await Assert.That(state!.Value.Failures).IsEqualTo(0);
        await Assert.That(state.Value.LockedUntil!.Value).IsGreaterThan(DateTimeOffset.UtcNow.AddMinutes(10));
    }

    [Then("die Adresse steht nirgends im Klartext")]
    public async Task ThenNoPlaintext()
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """SELECT count(*) FROM "UnknownSignIns" u WHERE u::text ILIKE '%' || @address || '%'""", connection);
        command.Parameters.AddWithValue("address", _address.Split('@')[0]);
        await Assert.That((long)(await command.ExecuteScalarAsync())!).IsEqualTo(0);
        await Assert.That(KeyOf(_address).Length).IsEqualTo(64);
    }

    [When("je ein falsches Passwort in kleiner und in großer Schreibweise eingeht")]
    public async Task WhenBothSpellings()
    {
        using var client = new ApiClient();
        await WrongPasswordAsync(client, _address.ToLowerInvariant());
        await WrongPasswordAsync(client, _address.ToUpperInvariant());
    }

    [Then("zählt für die Adresse ein gemeinsamer Stand von {int} Fehlversuchen")]
    public async Task ThenSharedCount(int failures) =>
        await Assert.That((await StateAsync(KeyOf(_address)))?.Failures).IsEqualTo(failures);

    [Given("ein Zählstand von vor 25 Stunden und einer von vor 23 Stunden")]
    public async Task GivenOldAndRecent()
    {
        (_old, _recent) = (KeyOf(AccountFixture.NewAddress()), KeyOf(AccountFixture.NewAddress()));
        await using var connection = await OpenAsync();
        foreach (var (key, hours) in new[] { (_old, 25), (_recent, 23) })
        {
            await using var command = new NpgsqlCommand(
                """INSERT INTO "UnknownSignIns" ("Key", "Failures", "LastAttemptAt") VALUES (@key, 1, @at)""", connection);
            command.Parameters.AddWithValue("key", key);
            command.Parameters.AddWithValue("at", DateTimeOffset.UtcNow.AddHours(-hours));
            await command.ExecuteNonQueryAsync();
        }
    }

    [When("abgelaufene Zählstände entfernt werden")]
    public async Task WhenRemovesExpired()
    {
        var app = await AppUnderTest.GetAsync();
        await using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(await app.GetConnectionStringAsync("appdb")).Options);
        await UnknownSignInStore.RemoveExpiredAsync(database, DateTimeOffset.UtcNow, CancellationToken.None);
    }

    [Then("bleibt nur der jüngere erhalten")]
    public async Task ThenOnlyRecentRemains()
    {
        await Assert.That(await StateAsync(_old)).IsNull();
        await Assert.That(await StateAsync(_recent)).IsNotNull();
    }
}
