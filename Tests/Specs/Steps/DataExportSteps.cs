using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class DataExportSteps : IDisposable
{
    private const string Export = "/api/account/export";

    private readonly string _address = AccountFixture.NewAddress();
    private readonly string _otherAddress = AccountFixture.NewAddress();
    private readonly ApiClient _anonymous = new();
    private readonly ApiClient _other = new();
    private Actor? _actor;
    private ApiClient? _plain;
    private HttpResponseMessage? _response;
    private string _body = "";
    private string _id = "";
    private readonly List<string> _secrets = [];
    private string _otherId = "";

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var app = await AppUnderTest.GetAsync();
        var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<string?> TextAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (await command.ExecuteScalarAsync()) as string;
    }

    private static Task<string?> IdOfAsync(string address) =>
        TextAsync("""SELECT "Id" FROM "AspNetUsers" WHERE "NormalizedEmail" = upper(@e)""", ("e", address));

    private async Task SetUpActorAsync()
    {
        _actor = new Actor(_address);
        await _actor.SetUpAsync();
        _id = (await IdOfAsync(_address))!;
    }

    private async Task BlockAndUnblockAsync() =>
        await AdminFixture.AsInitialAsync(async admin =>
        {
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/block", new { })).EnsureSuccessStatusCode();
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/unblock", new { })).EnsureSuccessStatusCode();
            return true;
        });

    private JsonElement ExportJson() => JsonDocument.Parse(_body).RootElement;

    private async Task FetchAsync(ApiClient client)
    {
        _response = await client.GetAsync(Export);
        _body = await _response.Content.ReadAsStringAsync();
    }

    [Given("ein Konto mit Passkey, Anzeigename, Nachrichtenverlauf und Einträgen im Admin-Protokoll")]
    public async Task GivenFullAccount()
    {
        await SetUpActorAsync();
        (await _actor!.Api.PutAsync("/api/profile/display-name", new { displayName = "Anna Export" })).EnsureSuccessStatusCode();
        await BlockAndUnblockAsync();
        await _actor.SignInAfterRevocationAsync(); // die Sperre hat die Sitzung beendet
        await WaitForConfirmationInHistoryAsync();
    }

    // Der Verlauf wird kurz nach der Zustellung vermerkt.
    private async Task WaitForConfirmationInHistoryAsync()
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30)
            && await TextAsync("""SELECT count(*)::text FROM "MessageHistory" WHERE "AccountId" = @id""", ("id", _id)) == "0")
            await Task.Delay(250);
    }

    [When("der Inhaber den Export anfordert")]
    public Task WhenExports() => FetchAsync(_actor?.Api ?? _plain!);

    [Then("erhält er eine JSON-Datei mit seinen Daten")]
    public async Task ThenJsonWithData()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(_response.Content.Headers.ContentType!.MediaType).IsEqualTo("application/json");
        var account = (ExportJson()).GetProperty("account");
        await Assert.That(account.GetProperty("email").GetString()).IsEqualTo(_address);
        await Assert.That(account.GetProperty("displayName").GetString()).IsEqualTo("Anna Export");
        await Assert.That(account.GetProperty("emailConfirmed").GetBoolean()).IsTrue();
    }

    [Then("sie nennt den Passkey, die Protokolleinträge und den Nachrichtenverlauf")]
    public async Task ThenListsPasskeyLogAndHistory()
    {
        var json = ExportJson();
        await Assert.That(json.GetProperty("passkeys").GetArrayLength()).IsEqualTo(1);
        await Assert.That(json.GetProperty("passkeys")[0].GetProperty("name").GetString()).IsNotEmpty();
        var log = json.GetProperty("adminLog").EnumerateArray().Select(e => (Action: e.GetProperty("action").GetString()!,
            Role: e.GetProperty("role").GetString()!)).ToList();
        await Assert.That(log).IsEquivalentTo(new[] { ("Block", "target"), ("Unblock", "target") });
        await Assert.That(json.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("kind").GetString()))
            .Contains("Confirmation");
    }

    [Given("ein Konto mit Passwort, zweitem Faktor, Wiederherstellungscodes und Passkey")]
    public async Task GivenSecretsEverywhere()
    {
        await SetUpActorAsync();
        var setup = await (await _actor!.Api.PostAsync("/api/auth/two-factor/setup", new { })).Content.ReadFromJsonAsync<JsonElement>();
        var key = setup.GetProperty("sharedKey").GetString()!;
        var enabled = await _actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(key, Totp.Window()) });
        enabled.EnsureSuccessStatusCode();
        _secrets.Add(key);
        _secrets.AddRange((await enabled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes")
            .EnumerateArray().Select(c => c.GetString()!));
        await BlockAndUnblockAsync();
        await _actor.SignInAfterRevocationAsync();
        // Was in der Datenbank steht und nirgends im Export vorkommen darf.
        _secrets.Add((await TextAsync("""SELECT "PasswordHash" FROM "AspNetUsers" WHERE "Id" = @id""", ("id", _id)))!);
        _secrets.Add((await TextAsync("""SELECT "SecurityStamp" FROM "AspNetUsers" WHERE "Id" = @id""", ("id", _id)))!);
        _secrets.Add((await TextAsync("""SELECT "ActorId" FROM "AdminAudit" WHERE "TargetId" = @id LIMIT 1""", ("id", _id)))!); // Kennung des Administrators
        var passkeys = await (await _actor.Api.GetAsync("/api/auth/passkeys")).Content.ReadFromJsonAsync<JsonElement>();
        _secrets.AddRange(passkeys.EnumerateArray().Select(p => p.GetProperty("id").GetString()!));
    }

    [Then("enthält die Datei weder Hash noch Schlüssel, Codes, Stempel oder fremde Kennungen")]
    public async Task ThenNoSecrets()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(_secrets.Count).IsGreaterThan(8); // Schlüssel, Codes, Hash, Stempel, Administrator, Passkey
        foreach (var secret in _secrets) await Assert.That(_body).DoesNotContain(secret);
        foreach (var name in new[] { "passwordHash", "securityStamp", "sharedKey", "recoveryCode", "actorId", "targetId" })
            await Assert.That(_body.ToLowerInvariant()).DoesNotContain(name.ToLowerInvariant());
        await Assert.That(_body).DoesNotContain(_id);
    }

    [Given("ein Konto mit Passkey, das für den Export nur mit Passwort angemeldet ist")]
    public async Task GivenPasskeyAccountWithPasswordSession()
    {
        await SetUpActorAsync();
        (await _actor!.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _actor.SignInWithPasswordAsync();
    }

    [Then("wird der Export abgelehnt")]
    public async Task ThenRefused()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(_body).Contains("auth.strong_sign_in_required");
    }

    [When("jemand ohne Sitzung den Export anfordert")]
    public Task WhenAnonymousExports() => FetchAsync(_anonymous);

    [Then("wird der Export als nicht angemeldet abgelehnt")]
    public async Task ThenUnauthorized() =>
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

    [Given("zwei Konten mit eigenen Daten")]
    public async Task GivenTwoAccounts()
    {
        _plain = new ApiClient();
        await AccountFixture.CreateConfirmedAsync(_plain, _address);
        (await _plain.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password })).EnsureSuccessStatusCode();
        (await _plain.PutAsync("/api/profile/display-name", new { displayName = "Anna Eins" })).EnsureSuccessStatusCode();
        await AccountFixture.CreateConfirmedAsync(_other, _otherAddress);
        (await _other.PostAsync("/api/auth/login", new { email = _otherAddress, password = AccountFixture.Password })).EnsureSuccessStatusCode();
        (await _other.PutAsync("/api/profile/display-name", new { displayName = "Bernd Zwei" })).EnsureSuccessStatusCode();
        _id = (await IdOfAsync(_address))!;
        _otherId = (await IdOfAsync(_otherAddress))!;
    }

    [When("das erste Konto den Export anfordert")]
    public Task WhenFirstExports() => FetchAsync(_plain!);

    [Then("enthält die Datei nichts vom zweiten Konto")]
    public async Task ThenNothingOfTheOther()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(_body).Contains("Anna Eins");
        await Assert.That(_body).DoesNotContain(_otherAddress);
        await Assert.That(_body).DoesNotContain("Bernd Zwei");
        await Assert.That(_body).DoesNotContain(_otherId);
    }

    [Given("ein Konto mit Anzeigename")]
    public async Task GivenAccountWithName()
    {
        _plain = new ApiClient();
        await AccountFixture.CreateConfirmedAsync(_plain, _address);
        (await _plain.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password })).EnsureSuccessStatusCode();
        (await _plain.PutAsync("/api/profile/display-name", new { displayName = "Anna Datei" })).EnsureSuccessStatusCode();
    }

    [Then("ist die Antwort als Datei gekennzeichnet")]
    public async Task ThenAttachment()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var disposition = _response.Content.Headers.ContentDisposition!;
        await Assert.That(disposition.DispositionType).IsEqualTo("attachment");
        await Assert.That(disposition.FileName!.Trim('"')).IsEqualTo("account-export.json");
    }

    [Then("sie ist von der Zwischenspeicherung ausgenommen")]
    public async Task ThenNotCached() =>
        await Assert.That(string.Join(",", _response!.Headers.CacheControl?.NoStore == true ? "no-store" : "")).IsEqualTo("no-store");

    public void Dispose()
    {
        _anonymous.Dispose();
        _other.Dispose();
        _plain?.Dispose();
        _actor?.Dispose();
    }
}
