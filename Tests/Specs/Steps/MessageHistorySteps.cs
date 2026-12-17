using System.Diagnostics;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class MessageHistorySteps : IDisposable
{
    private const int ConfirmationKind = 0;
    private const int AccountDeletedKind = 19;

    private readonly ApiClient _api = new();
    private readonly string _address = AccountFixture.NewAddress();
    private string _id = "";
    private List<string> _columns = [];

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var app = await AppUnderTest.GetAsync();
        var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T));
    }

    private Task<long> EntriesAsync(int? kind = null) => ScalarAsync<long>(
        """SELECT count(*) FROM "MessageHistory" WHERE "AccountId" = @id AND (@kind::integer IS NULL OR "Kind" = @kind::integer)""",
        ("id", _id), ("kind", (object?)kind ?? DBNull.Value));

    // Der Verlauf wird nach der Zustellung vermerkt, also kurz danach.
    private async Task WaitForEntryAsync(int kind)
    {
        var watch = Stopwatch.StartNew();
        while (await EntriesAsync(kind) == 0 && watch.Elapsed < TimeSpan.FromSeconds(30)) await Task.Delay(250);
    }

    [Given("ein Konto, dem eine Nachricht zugestellt wurde")]
    public async Task GivenDeliveredMessage()
    {
        await AccountFixture.CreateConfirmedAsync(_api, _address); // die Bestätigung ist die zugestellte Nachricht
        _id = await ScalarAsync<string>("""SELECT "Id" FROM "AspNetUsers" WHERE "NormalizedEmail" = upper(@e)""", ("e", _address));
    }

    [When("der Verlauf des Kontos gelesen wird")]
    public Task WhenHistoryRead() => WaitForEntryAsync(ConfirmationKind);

    [Then("nennt er Art und Zeitpunkt der Nachricht")]
    public async Task ThenNamesKindAndTime()
    {
        await Assert.That(await EntriesAsync(ConfirmationKind)).IsEqualTo(1L);
        await Assert.That(await ScalarAsync<double>(
            """SELECT extract(epoch FROM (now() - "At"))::double precision FROM "MessageHistory" WHERE "AccountId" = @id AND "Kind" = 0""",
            ("id", _id))).IsBetween(0, 300);
    }

    [When("der Aufbau des Verlaufs gelesen wird")]
    public async Task WhenLayoutRead()
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """SELECT column_name FROM information_schema.columns WHERE table_name = 'MessageHistory' ORDER BY column_name""",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) _columns.Add(reader.GetString(0));
    }

    [Then("besteht er nur aus Konto, Art und Zeitpunkt")]
    public async Task ThenOnlyAccountKindTime() =>
        await Assert.That(_columns).IsEquivalentTo(["AccountId", "At", "Id", "Kind"]); // Id ist nur der Zeilenschlüssel

    [Given("ein Konto mit Verlauf, dessen Löschzeitpunkt erreicht ist")]
    public async Task GivenHistoryAndDue()
    {
        await GivenDeliveredMessage();
        await WaitForEntryAsync(ConfirmationKind);
        (await _api.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        (await _api.PostAsync("/api/account/deletion", new { })).EnsureSuccessStatusCode();
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """UPDATE "AspNetUsers" SET "DeletionDueAt" = now() - interval '1 minute' WHERE "Id" = @id""", connection);
        command.Parameters.AddWithValue("id", _id);
        await command.ExecuteNonQueryAsync();
    }

    [When("das Konto gelöscht wurde")]
    public async Task WhenAccountDeleted()
    {
        var watch = Stopwatch.StartNew();
        while (await ScalarAsync<bool>("""SELECT EXISTS (SELECT 1 FROM "AspNetUsers" WHERE "Id" = @id)""", ("id", _id))
            && watch.Elapsed < TimeSpan.FromSeconds(60))
            await Task.Delay(500);
        // Auch die Abschlussnachricht ist ausgeliefert, damit nach dem Löschen nichts mehr hinzukommt.
        await Mailbox.WaitForAsync(_address, "Dein Konto wurde gelöscht");
        await Task.Delay(TimeSpan.FromSeconds(2));
    }

    [Then("bleibt kein Eintrag des Verlaufs übrig")]
    public async Task ThenNoEntryLeft()
    {
        await Assert.That(await EntriesAsync()).IsEqualTo(0L);
        await Assert.That(await EntriesAsync(AccountDeletedKind)).IsEqualTo(0L);
    }

    public void Dispose() => _api.Dispose();
}
