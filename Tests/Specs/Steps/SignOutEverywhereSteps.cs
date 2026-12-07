using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class SignOutEverywhereSteps : IDisposable
{
    private const string Origin = "https://localhost:4200";
    private const string Path = "/api/auth/sign-out-everywhere";

    private readonly ApiClient _first = new();
    private readonly ApiClient _second = new();
    private readonly string _address = AccountFixture.NewAddress();
    private readonly SoftwareAuthenticator _device = new();
    private string _key = "";
    private long _used;
    private (string AccountId, string Token) _link;
    private HttpStatusCode _status;
    private TimeSpan _elapsed;
    private Stopwatch _since = new();

    private async Task SignInAsync(ApiClient client, string? address = null) =>
        (await client.PostAsync("/api/auth/login", new { email = address ?? _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();

    private static async Task<HttpStatusCode> MeAsync(ApiClient client) => (await client.GetAsync("/api/auth/me")).StatusCode;

    private static async Task SignOutEverywhereAsync(ApiClient client) =>
        await Assert.That((await client.PostAsync(Path, new { })).StatusCode).IsEqualTo(HttpStatusCode.NoContent);

    private async Task EnableTwoFactorAsync()
    {
        var setup = await (await _first.PostAsync("/api/auth/two-factor/setup", new { })).Content.ReadFromJsonAsync<JsonElement>();
        _key = setup.GetProperty("sharedKey").GetString()!;
        _used = Totp.Window();
        (await _first.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(_key, _used) })).EnsureSuccessStatusCode();
    }

    /// <summary>Jeder App-Code gilt nur einmal: das nächste noch unbenutzte Zeitfenster.</summary>
    private string NextCode() => Totp.CodeAt(_key, Math.Max(_used + 1, Totp.Window()));

    private static async Task<string> OptionsAsync(ApiClient client, string path)
    {
        var response = await client.PostAsync(path, new { });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    [Given("ein Konto ist auf zwei Geräten angemeldet")]
    public async Task GivenTwoDevices()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        await SignInAsync(_second);
        _since = Stopwatch.StartNew();
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.OK);
    }

    [When("der Inhaber sich auf dem ersten Gerät überall abmeldet")]
    public Task WhenSignsOutEverywhere() => SignOutEverywhereAsync(_first);

    [Then("ist das erste Gerät sofort abgemeldet")]
    public async Task ThenFirstSignedOut() => await Assert.That(await MeAsync(_first)).IsEqualTo(HttpStatusCode.Unauthorized);

    [Then("das zweite Gerät ist innerhalb von 1 Minute abgemeldet")]
    public async Task ThenSecondSignedOut()
    {
        var watch = Stopwatch.StartNew();
        while (await MeAsync(_second) != HttpStatusCode.Unauthorized && watch.Elapsed < TimeSpan.FromSeconds(60))
            await Task.Delay(500);
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(60));
    }

    [When("der Inhaber sich überall abmeldet und das zweite Gerät sofort etwas ändern will")]
    public async Task WhenSecondActsAtOnce()
    {
        await SignOutEverywhereAsync(_first);
        _status = (await _second.PutAsync("/api/profile/display-name", new { displayName = "Alt" })).StatusCode;
        _elapsed = _since.Elapsed;
    }

    [Then("wird die Änderung des zweiten Geräts abgelehnt")]
    public async Task ThenChangeRefused()
    {
        await Assert.That(_status).IsEqualTo(HttpStatusCode.Unauthorized);
        // Im Testlauf wird alle 2 s ohnehin geprüft. Dauerte es länger, hätte dieses Scenario nichts bewiesen.
        await Assert.That(_elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    [Given("ein angemeldetes Konto mit zweitem Faktor und Passkey")]
    public async Task GivenFactors()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        var options = await OptionsAsync(_first, "/api/auth/passkeys/creation-options");
        (await _first.PostAsync("/api/auth/passkeys/register", new { credentialJson = _device.Create(options, Origin) }))
            .EnsureSuccessStatusCode();
        await EnableTwoFactorAsync();
    }

    [When("dieses Konto sich überall abmeldet")]
    public Task WhenThisAccountSignsOut() => SignOutEverywhereAsync(_first);

    [Then("gelingt die Anmeldung mit Passwort und demselben zweiten Faktor")]
    public async Task ThenPasswordAndFactorWork()
    {
        await SignInAsync(_second);
        var answer = await _second.PostAsync("/api/auth/login/two-factor", new { code = NextCode() });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("die Anmeldung mit dem vorhandenen Passkey gelingt")]
    public async Task ThenPasskeyWorks()
    {
        using var other = new ApiClient();
        var options = await OptionsAsync(other, "/api/auth/passkeys/request-options");
        var answer = await other.PostAsync("/api/auth/passkeys/sign-in",
            new { credentialJson = _device.Get(options, Origin, "localhost") });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Given("auf einem zweiten Gerät ist der zweite Faktor noch offen")]
    public async Task GivenPendingSecondFactor()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        await EnableTwoFactorAsync();
        await SignInAsync(_second); // 200: zweiter Faktor offen
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("beginnt auf dem zweiten Gerät mit einem gültigen Code keine Sitzung")]
    public async Task ThenPendingRejected()
    {
        var answer = await _second.PostAsync("/api/auth/login/two-factor", new { code = NextCode() });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Given("ein angemeldetes Konto mit einem unbenutzten Link zum Zurücksetzen")]
    public async Task GivenResetLink()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        (await _second.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        _link = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
    }

    [Then("wird der unbenutzte Link abgelehnt")]
    public async Task ThenLinkRejected()
    {
        var answer = await _second.PostAsync("/api/auth/reset-password",
            new { accountId = _link.AccountId, token = _link.Token, password = "ein-neues-langes-passwort" });
        await Assert.That(answer.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Then("erhält er die Nachricht {string}")]
    public async Task ThenMail(string subject) => await Mailbox.WaitForAsync(_address, subject);

    [Given("zwei angemeldete Konten")]
    public async Task GivenTwoAccounts()
    {
        var other = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await AccountFixture.CreateConfirmedAsync(_second, other);
        await SignInAsync(_first);
        await SignInAsync(_second, other);
    }

    [When("das erste Konto sich überall abmeldet")]
    public Task WhenFirstAccountSignsOut() => SignOutEverywhereAsync(_first);

    [Then("bleibt das zweite Konto angemeldet")]
    public async Task ThenSecondStays()
    {
        await Task.Delay(TimeSpan.FromSeconds(3)); // länger als das Prüfintervall des Testlaufs
        await Assert.That(await MeAsync(_second)).IsEqualTo(HttpStatusCode.OK);
    }

    [When("jemand ohne Sitzung überall abmelden aufruft")]
    public async Task WhenAnonymous() => _status = (await _first.PostAsync(Path, new { })).StatusCode;

    [Then("wird der Aufruf als nicht angemeldet abgelehnt")]
    public async Task ThenUnauthorized() => await Assert.That(_status).IsEqualTo(HttpStatusCode.Unauthorized);

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
        _device.Dispose();
    }
}
