using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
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

    [Then("wird der Vorgang angenommen")]
    public async Task ThenAccepted() => await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.OK);

    public void Dispose() => _actor?.Dispose();
}
