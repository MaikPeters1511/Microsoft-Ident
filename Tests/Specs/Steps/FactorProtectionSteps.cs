using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class FactorProtectionSteps : IDisposable
{
    private Actor _actor = null!;
    private readonly List<(HttpStatusCode Status, string? Code)> _results = [];
    private HttpResponseMessage? _response;

    private async Task SignInWithPasswordOnlyAsync()
    {
        (await _actor.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _actor.SignInWithPasswordAsync();
    }

    private async Task<JsonElement> PasskeysAsync() =>
        await (await _actor.Api.GetAsync("/api/auth/passkeys")).Content.ReadFromJsonAsync<JsonElement>();

    [Given("ein Administrator mit Passkey, der nur mit Passwort angemeldet ist")]
    public async Task GivenWeakAdmin()
    {
        _actor = await AdminFixture.NewAdministratorAsync();
        await SignInWithPasswordOnlyAsync();
    }

    [Given("ein gewöhnliches Konto mit Passkey, das nur mit Passwort angemeldet ist")]
    public async Task GivenWeakUser()
    {
        _actor = new Actor();
        await _actor.SetUpAsync();
        await SignInWithPasswordOnlyAsync();
    }

    [When("er Passkeys und 2FA ändern will")]
    public async Task WhenChangesFactors()
    {
        var id = (await PasskeysAsync())[0].GetProperty("id").GetString();
        var responses = new List<HttpResponseMessage>
        {
            await _actor.Api.PostAsync("/api/auth/passkeys/creation-options", new { }),
            await _actor.Api.PostAsync("/api/auth/passkeys/register", new { credentialJson = "{}" }),
            await _actor.Api.DeleteAsync($"/api/auth/passkeys/{id}"),
            await _actor.Api.PostAsync("/api/auth/two-factor/setup", new { }),
            await _actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = "000000" }),
            await _actor.Api.PostAsync("/api/auth/two-factor/disable", new { }),
            await _actor.Api.PostAsync("/api/auth/two-factor/recovery-codes", new { }),
        };
        foreach (var response in responses)
        {
            var body = await response.Content.ReadAsStringAsync();
            _results.Add((response.StatusCode, body.Length == 0 ? null
                : JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetString()));
        }
    }

    [Then("wird jede Änderung wegen fehlender starker Anmeldung abgelehnt")]
    public async Task ThenAllRefused()
    {
        await Assert.That(_results.Count).IsEqualTo(7);
        await Assert.That(_results.All(r =>
            r == (HttpStatusCode.Forbidden, "admin.strong_authentication_required"))).IsTrue();
    }

    [Then("er besitzt weiterhin genau einen Passkey ohne 2FA")]
    public async Task ThenUnchanged()
    {
        await Assert.That((await PasskeysAsync()).GetArrayLength()).IsEqualTo(1);
        var status = await (await _actor.Api.GetAsync("/api/auth/two-factor")).Content.ReadFromJsonAsync<JsonElement>();
        await Assert.That(status.GetProperty("enabled").GetBoolean()).IsFalse();
    }

    [When("es einen weiteren Passkey-Vorgang beginnt")]
    public async Task WhenStartsAnother() =>
        _response = await _actor.Api.PostAsync("/api/auth/passkeys/creation-options", new { });

    [Given("ein stark angemeldeter Administrator mit genau einem Passkey")]
    public async Task GivenStrongAdminWithOnePasskey() => _actor = await AdminFixture.NewAdministratorAsync();

    [When("er diesen Passkey löschen will")]
    public async Task WhenDeletesTheOnlyPasskey()
    {
        var id = (await PasskeysAsync())[0].GetProperty("id").GetString();
        _response = await _actor.Api.DeleteAsync($"/api/auth/passkeys/{id}");
    }

    [Then("wird dies wegen des letzten Faktors abgelehnt")]
    public async Task ThenRefusedAsLastFactor()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        var body = await _response.Content.ReadFromJsonAsync<JsonElement>();
        await Assert.That(body.GetProperty("code").GetString()).IsEqualTo("admin.last_factor");
    }

    private readonly List<Actor> _admins = [];
    private readonly List<(HttpStatusCode Passkey, HttpStatusCode TwoFactor)> _pairs = [];

    [Given("{int} stark angemeldete Administratoren mit Passkey und 2FA")]
    public async Task GivenAdminsWithBothFactors(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var admin = await AdminFixture.NewAdministratorAsync();
            _admins.Add(admin);
            var setup = await (await admin.Api.PostAsync("/api/auth/two-factor/setup", new { }))
                .Content.ReadFromJsonAsync<JsonElement>();
            (await admin.Api.PostAsync("/api/auth/two-factor/enable",
                new { code = Totp.Code(setup.GetProperty("sharedKey").GetString()!) })).EnsureSuccessStatusCode();
        }
    }

    [When("jeder gleichzeitig seinen Passkey löscht und seine 2FA deaktiviert")]
    public async Task WhenRemovesBoth()
    {
        foreach (var admin in _admins)
        {
            var list = await (await admin.Api.GetAsync("/api/auth/passkeys")).Content.ReadFromJsonAsync<JsonElement>();
            var id = list[0].GetProperty("id").GetString();
            var (passkey, twoFactor) = await WhileRowIsHeldAsync(admin.Id,
                () => admin.Api.DeleteAsync($"/api/auth/passkeys/{id}"),
                () => admin.Api.PostAsync("/api/auth/two-factor/disable", new { }));
            _pairs.Add((passkey.StatusCode, twoFactor.StatusCode));
        }
    }

    // Zufällige Gleichzeitigkeit genügt nicht: Ohne Kontosperre blieb das Scenario damit grün. Deshalb hält der
    // Test die Kontozeile fest, bis beide Anfragen unterwegs sind. Mit Kontosperre warten beide vor der Prüfung;
    // ohne sie hätten beide schon geprüft und erlaubt.
    private static async Task<(HttpResponseMessage, HttpResponseMessage)> WhileRowIsHeldAsync(
        string accountId, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        var app = await AppUnderTest.GetAsync();
        await using var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("""SELECT 1 FROM "AspNetUsers" WHERE "Id" = @id FOR UPDATE""",
            connection, transaction))
        {
            hold.Parameters.AddWithValue("id", accountId);
            await hold.ExecuteScalarAsync();
        }
        var (a, b) = (first(), second());
        await Task.Delay(TimeSpan.FromSeconds(2));
        await transaction.RollbackAsync();
        return (await a, await b);
    }

    // Die zweite Anfrage endet mit 409 (letzter Faktor) oder 401, falls die erste schon die Sitzung erneuert hat.
    [Then("gelingt je Konto höchstens eine der beiden Anfragen")]
    public async Task ThenAtMostOneSucceeds() => await Assert.That(string.Join(" ", _pairs.Where(p =>
        p.Passkey == HttpStatusCode.NoContent && p.TwoFactor == HttpStatusCode.NoContent))).IsEqualTo("");

    [Then("jeder dieser Administratoren behält einen zweiten Faktor")]
    public async Task ThenAllKeepAFactor()
    {
        var bare = 0;
        foreach (var admin in _admins)
        {
            var details = await AdminFixture.AsInitialAsync(async initial =>
                await (await initial.Api.GetAsync($"/api/admin/users/{admin.Id}")).Content.ReadFromJsonAsync<JsonElement>());
            if (!details.GetProperty("twoFactorEnabled").GetBoolean() && details.GetProperty("passkeyCount").GetInt32() == 0)
                bare++;
        }
        await Assert.That(bare).IsEqualTo(0);
    }

    [Then("wird der Vorgang angenommen")]
    public async Task ThenAccepted() => await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);

    public void Dispose()
    {
        _actor?.Dispose();
        _admins.ForEach(a => a.Dispose());
    }
}
