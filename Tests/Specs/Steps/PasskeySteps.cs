using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class PasskeySteps : IDisposable
{
    private const string Origin = "https://localhost:4200";
    private const string StateCookie = "__Host-2fa";

    private readonly ApiClient _api = new();
    private readonly ApiClient _stranger = new();
    private readonly SoftwareAuthenticator _device = new();
    private readonly List<SoftwareAuthenticator> _extraDevices = [];
    private readonly string _address = AccountFixture.NewAddress();
    private HttpResponseMessage? _response;
    private readonly List<HttpStatusCode> _statuses = [];
    private string _totpKey = "";

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> OptionsAsync(ApiClient client, string path)
    {
        var response = await client.PostAsync(path, new { });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private static Task<HttpResponseMessage> RegisterAsync(ApiClient client, string credentialJson) =>
        client.PostAsync("/api/auth/passkeys/register", new { credentialJson });

    private static Task<HttpResponseMessage> PasskeySignInAsync(ApiClient client, string credentialJson) =>
        client.PostAsync("/api/auth/passkeys/sign-in", new { credentialJson });

    private async Task AddPasskeyAsync(SoftwareAuthenticator device)
    {
        var options = await OptionsAsync(_api, "/api/auth/passkeys/creation-options");
        (await RegisterAsync(_api, device.Create(options, Origin))).EnsureSuccessStatusCode();
    }

    private async Task<List<(string Id, string Name)>> ListAsync() =>
        [.. (await JsonAsync(await _api.GetAsync("/api/auth/passkeys"))).EnumerateArray()
            .Select(p => (p.GetProperty("id").GetString()!, p.GetProperty("name").GetString()!))];

    private async Task LogoutAsync() => (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();

    private async Task<(string Answer, string State)> AnswerAsync(ApiClient client, string origin = Origin)
    {
        var options = await OptionsAsync(client, "/api/auth/passkeys/request-options");
        var state = client.CookieValue(StateCookie);
        return (_device.Get(options, origin, "localhost"), state);
    }

    [Given("ein angemeldeter Passkey-Inhaber")]
    public async Task GivenOwner()
    {
        await AccountFixture.CreateConfirmedAsync(_api, _address);
        (await _api.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
    }

    [Given("ein angemeldeter Passkey-Inhaber mit {int} Passkeys")]
    public async Task GivenOwnerWithPasskeys(int count)
    {
        await GivenOwner();
        for (var i = 0; i < count; i++)
        {
            var device = new SoftwareAuthenticator();
            _extraDevices.Add(device);
            await AddPasskeyAsync(device);
        }
    }

    [Given("ein abgemeldetes Konto mit Passkey")]
    public async Task GivenSignedOutWithPasskey()
    {
        await GivenOwner();
        await AddPasskeyAsync(_device);
        await LogoutAsync();
    }

    [Given("ein abgemeldetes Konto mit Passkey mit Zähler")]
    public Task GivenWithCounter() => GivenSignedOutWithPasskey();

    [Given("ein abgemeldetes Konto mit Passkey ohne Zähler")]
    public Task GivenWithoutCounter()
    {
        _device.HasCounter = false;
        return GivenSignedOutWithPasskey();
    }

    [Given("ein abgemeldetes Konto mit Passkey und aktivierter 2FA")]
    public async Task GivenWithPasskeyAnd2Fa()
    {
        await GivenOwner();
        await AddPasskeyAsync(_device);
        _totpKey = (await JsonAsync(await _api.PostAsync("/api/auth/two-factor/setup", new { })))
            .GetProperty("sharedKey").GetString()!;
        (await _api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.Code(_totpKey) })).EnsureSuccessStatusCode();
        await LogoutAsync();
    }

    [Given("ein abgemeldetes Konto, dessen Passkey gelöscht wurde")]
    public async Task GivenDeletedPasskey()
    {
        await GivenOwner();
        await AddPasskeyAsync(_device);
        (await _api.DeleteAsync($"/api/auth/passkeys/{(await ListAsync()).Single().Id}")).EnsureSuccessStatusCode();
        await LogoutAsync();
    }

    [Given("5 falsche Passwörter wurden für dieses Konto eingegeben")]
    public async Task GivenLocked()
    {
        for (var i = 0; i < 5; i++)
            await _api.PostAsync("/api/auth/login", new { email = _address, password = "falsches-passwort" });
        await Mailbox.WaitForAsync(_address, "Dein Konto ist vorübergehend gesperrt");
    }

    [When("er einen Passkey anlegt")]
    public Task WhenAdds() => AddPasskeyAsync(_device);

    [When("er den Vorgang beginnt und am Gerät abbricht")]
    public Task WhenAborts() => OptionsAsync(_api, "/api/auth/passkeys/creation-options");

    [When("er einen weiteren hinzufügen will")]
    public async Task WhenOneMore() =>
        _response = await _api.PostAsync("/api/auth/passkeys/creation-options", new { });

    [When("eine für ein anderes Konto erzeugte Registrierung samt Zustand eingereicht wird")]
    public async Task WhenForeignRegistration()
    {
        var other = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(_stranger, other);
        (await _stranger.PostAsync("/api/auth/login", new { email = other, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        var options = await OptionsAsync(_stranger, "/api/auth/passkeys/creation-options");
        _api.SetCookie(StateCookie, _stranger.CookieValue(StateCookie));
        _response = await RegisterAsync(_api, _device.Create(options, Origin));
    }

    [When("eine eingelöste Registrierung nach dem Löschen samt Cookie erneut eingereicht wird")]
    public async Task WhenReplaysRegistration()
    {
        var options = await OptionsAsync(_api, "/api/auth/passkeys/creation-options");
        var state = _api.CookieValue(StateCookie);
        var answer = _device.Create(options, Origin);
        (await RegisterAsync(_api, answer)).EnsureSuccessStatusCode();
        (await _api.DeleteAsync($"/api/auth/passkeys/{(await ListAsync()).Single().Id}")).EnsureSuccessStatusCode();
        _api.SetCookie(StateCookie, state);
        _response = await RegisterAsync(_api, answer);
    }

    [Then("erscheint der Passkey in seiner Liste")]
    public async Task ThenListed() => await Assert.That((await ListAsync()).Single().Name).IsEqualTo("Passkey 1");

    [Then("er erhält die Nachricht {string}")]
    public Task ThenMail(string subject) => Mailbox.WaitForAsync(_address, subject);

    [Then("wird kein Passkey gespeichert")]
    public async Task ThenNothingStored() => await Assert.That(await ListAsync()).IsEmpty();

    [Then("ein neuer Versuch gelingt")]
    public async Task ThenRetryWorks()
    {
        await AddPasskeyAsync(_device);
        await Assert.That((await ListAsync()).Count).IsEqualTo(1);
    }

    [Then("wird dies mit der Begründung {string} abgelehnt")]
    public async Task ThenRefusedWith(string code)
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        var body = await _response.Content.ReadFromJsonAsync<JsonElement>();
        await Assert.That(body.GetProperty("code").GetString()).IsEqualTo(code);
    }

    [Then("wird sie abgelehnt und nichts gespeichert")]
    public async Task ThenRejectedRegistration()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await ListAsync()).IsEmpty();
    }

    [When("der Inhaber sich mit diesem Passkey anmeldet")]
    public async Task WhenSignsIn() => _response = await PasskeySignInAsync(_api, (await AnswerAsync(_api)).Answer);

    [When("jemand sich mit dem gelöschten Passkey anmeldet")]
    public Task WhenUsesDeleted() => WhenSignsIn();

    [When("eine bereits eingelöste Antwort samt Cookie erneut eingereicht wird")]
    public async Task WhenReplays()
    {
        var (answer, state) = await AnswerAsync(_api);
        (await PasskeySignInAsync(_api, answer)).EnsureSuccessStatusCode();
        _stranger.SetCookie(StateCookie, state);
        _response = await PasskeySignInAsync(_stranger, answer);
        await LogoutAsync();
    }

    [When("dieselbe Antwort 10-mal gleichzeitig eingereicht wird")]
    public async Task WhenReplaysInParallel()
    {
        var (answer, state) = await AnswerAsync(_api);
        var clients = Enumerable.Range(0, 10).Select(_ => new ApiClient()).ToList();
        foreach (var client in clients) client.SetCookie(StateCookie, state);
        var responses = await Task.WhenAll(clients.Select(c => PasskeySignInAsync(c, answer)));
        _statuses.AddRange(responses.Select(r => r.StatusCode));
        clients.ForEach(c => c.Dispose());
    }

    [When("eine Antwort ohne passenden Anmeldevorgang eingereicht wird")]
    public async Task WhenNoCeremony()
    {
        var (answer, _) = await AnswerAsync(_stranger);
        _response = await PasskeySignInAsync(_api, answer);
    }

    [When("eine Antwort von einer fremden Origin eingereicht wird")]
    public async Task WhenForeignOrigin() =>
        _response = await PasskeySignInAsync(_api, (await AnswerAsync(_api, "https://evil.test")).Answer);

    [When("der Authenticator den Benutzer nicht verifiziert")]
    public async Task WhenNotVerified()
    {
        _device.UserVerified = false;
        await WhenSignsIn();
    }

    [When("nur ein Passkey-Vorgang begonnen und dann ein App-Code eingereicht wird")]
    public async Task WhenCodeAfterPasskeyOptions()
    {
        await OptionsAsync(_api, "/api/auth/passkeys/request-options");
        _response = await _api.PostAsync("/api/auth/login/two-factor", new { code = Totp.Code(_totpKey, 1) });
    }

    private string _pendingAnswer = "";

    [Given("eine angemeldete Person hat eine Passkey-Anmeldung begonnen")]
    public async Task GivenStartedWhileSignedIn()
    {
        await GivenOwner();
        await AddPasskeyAsync(_device);
        _pendingAnswer = (await AnswerAsync(_api)).Answer;
    }

    [Given("ihre bisherige Sitzung wird widerrufen")]
    public async Task GivenRevokedElsewhere()
    {
        (await _stranger.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        (await _stranger.PostAsync("/api/auth/change-password",
            new { currentPassword = AccountFixture.Password, newPassword = "ein-neues-langes-passwort" }))
            .EnsureSuccessStatusCode();
        (await _stranger.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        // Länger als das Prüfintervall im Testlauf: Die nächste Anfrage prüft den Security Stamp.
        await Task.Delay(TimeSpan.FromSeconds(3));
    }

    [When("sie die Passkey-Anmeldung abschließt")]
    public async Task WhenFinishes()
    {
        _response = await PasskeySignInAsync(_api, _pendingAnswer);
    }

    [When("sie sich abmeldet und dann die Passkey-Anmeldung abschließt")]
    public async Task WhenLogsOutFirst()
    {
        await LogoutAsync();
        _response = await PasskeySignInAsync(_api, _pendingAnswer);
    }

    [Then("ist er per Passkey angemeldet")]
    public async Task ThenSignedIn()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That((await _api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Then("entsteht keine Passkey-Sitzung")]
    public async Task ThenNoSession()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await _api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await _stranger.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("entsteht genau eine Sitzung")]
    public async Task ThenExactlyOne()
    {
        await Assert.That(_statuses.Count(s => s == HttpStatusCode.NoContent)).IsEqualTo(1);
        await Assert.That(_statuses.Count(s => s == HttpStatusCode.Unauthorized)).IsEqualTo(9);
    }

    private async Task<HttpStatusCode> RenameAsync(ApiClient client, string id, string name) =>
        (await client.PutAsync($"/api/auth/passkeys/{id}", new { name })).StatusCode;

    [When("er seinen Passkey in {string} umbenennt")]
    public async Task WhenRenames(string name) =>
        await Assert.That(await RenameAsync(_api, (await ListAsync()).Single().Id, name))
            .IsEqualTo(HttpStatusCode.NoContent);

    [When("er einen leeren und einen zu langen Namen vergibt")]
    public async Task WhenInvalidNames()
    {
        var id = (await ListAsync()).Single().Id;
        await Assert.That(await RenameAsync(_api, id, "  ")).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await RenameAsync(_api, id, new string('a', 51))).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [When("er seinen Passkey löscht")]
    public async Task WhenDeletes() =>
        (await _api.DeleteAsync($"/api/auth/passkeys/{(await ListAsync()).Single().Id}")).EnsureSuccessStatusCode();

    [When("ein anderes Konto diesen Passkey umbenennen und löschen will")]
    public async Task WhenStrangerTouches()
    {
        var id = (await ListAsync()).Single().Id;
        var other = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(_stranger, other);
        (await _stranger.PostAsync("/api/auth/login", new { email = other, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        _statuses.Add(await RenameAsync(_stranger, id, "Gekapert"));
        _statuses.Add((await _stranger.DeleteAsync($"/api/auth/passkeys/{id}")).StatusCode);
        _statuses.Add((await _stranger.DeleteAsync("/api/auth/passkeys/gibt-es-nicht")).StatusCode);
    }

    [Then("zeigt seine Liste den Namen {string}")]
    public async Task ThenName(string name) => await Assert.That((await ListAsync()).Single().Name).IsEqualTo(name);

    [Then("die Anmeldung mit Passwort bleibt möglich")]
    public async Task ThenPasswordWorks()
    {
        await LogoutAsync();
        var response = await _api.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("wird beides wie ein unbekannter Passkey abgelehnt")]
    public async Task ThenUnknown() =>
        await Assert.That(_statuses).IsEquivalentTo(
            [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound]);

    public void Dispose()
    {
        _api.Dispose();
        _stranger.Dispose();
        _device.Dispose();
        _extraDevices.ForEach(d => d.Dispose());
    }
}
