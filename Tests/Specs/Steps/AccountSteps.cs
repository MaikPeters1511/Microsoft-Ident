using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

/// <summary>Profil, Passwortänderung und 2FA aus Sicht eines Kontoinhabers.</summary>
[Binding]
public sealed class AccountSteps : IDisposable
{
    private const string NewPassword = "ein-neues-langes-passwort";

    private readonly ApiClient _api = new();
    private readonly ApiClient _other = new();
    private readonly string _address = AccountFixture.NewAddress();
    private HttpResponseMessage? _response;
    private string _key = "";
    private long _enrolledWindow;
    private List<string> _recoveryCodes = [];
    private JsonElement _json;

    private static Task<HttpResponseMessage> LoginAsync(ApiClient client, string email, string password) =>
        client.PostAsync("/api/auth/login", new { email, password });

    private async Task SignInAsync(ApiClient client) =>
        (await LoginAsync(client, _address, AccountFixture.Password)).EnsureSuccessStatusCode();

    private Task<HttpResponseMessage> SecondFactorAsync(string code, bool recovery = false) => _api.PostAsync(
        recovery ? "/api/auth/login/recovery-code" : "/api/auth/login/two-factor", new { code });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task AssertSessionAsync(ApiClient client, bool expected) =>
        await Assert.That((await client.GetAsync("/api/auth/me")).StatusCode)
            .IsEqualTo(expected ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);

    private async Task<bool> TwoFactorEnabledAsync() =>
        (await JsonAsync(await _api.GetAsync("/api/auth/two-factor"))).GetProperty("enabled").GetBoolean();

    private static List<string> Codes(JsonElement json) =>
        [.. json.GetProperty("recoveryCodes").EnumerateArray().Select(c => c.GetString()!)];

    private async Task SetupKeyAsync() =>
        _key = (await JsonAsync(await _api.PostAsync("/api/auth/two-factor/setup", new { })))
            .GetProperty("sharedKey").GetString()!;

    private async Task EnableAsync()
    {
        await SetupKeyAsync();
        _enrolledWindow = Totp.Window();
        _response = await _api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(_key, _enrolledWindow) });
        _recoveryCodes = Codes(await JsonAsync(_response));
    }

    // Der Code der Einrichtung ist verbraucht; deshalb für die Anmeldung der des Nachbarfensters.
    private string FreshCode() => Totp.Code(_key, 1);

    [Given("ein angemeldeter Inhaber ohne 2FA")]
    public async Task GivenSignedIn()
    {
        await AccountFixture.CreateConfirmedAsync(_api, _address);
        await SignInAsync(_api);
    }

    [Given("ein angemeldeter Inhaber mit 2FA")]
    public async Task GivenSignedInWith2Fa()
    {
        await GivenSignedIn();
        await EnableAsync();
    }

    [Given("ein abgemeldetes Konto mit 2FA")]
    public async Task GivenSignedOutWith2Fa()
    {
        await GivenSignedInWith2Fa();
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
    }

    // Im Testlauf prüft die API den Security Stamp alle 2 Sekunden.
    [Given("seit der Anmeldung wurde die Sitzung erneut geprüft")]
    public async Task GivenSessionWasRevalidated() => await Task.Delay(TimeSpan.FromSeconds(3));

    private readonly List<string> _acceptedAgain = [];

    private async Task SignInWithAppCodeAsync(string code)
    {
        await SignInAsync(_api);
        (await SecondFactorAsync(code)).EnsureSuccessStatusCode();
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await SignInAsync(_api); // Passwort richtig, der zweite Faktor steht wieder aus
    }

    private async Task TryAgainAsync(string label, string code)
    {
        if ((await SecondFactorAsync(code)).StatusCode != HttpStatusCode.Unauthorized) _acceptedAgain.Add(label);
    }

    // Identity liest den Code als Zahl; für die Einmal-Verwendung darf die Schreibweise keine Rolle spielen.
    [When("ein benutzter App-Code in anderen Schreibweisen erneut eingegeben wird")]
    public async Task WhenUsedCodeIsAltered()
    {
        var code = FreshCode();
        await SignInWithAppCodeAsync(code);
        await TryAgainAsync("führende Null", "0" + code);
        await TryAgainAsync("Pluszeichen", "+" + code);
        await TryAgainAsync("Nullzeichen", code + "\0");
    }

    [When("er sich nacheinander mit zwei App-Codes anmeldet und dann den ersten erneut eingibt")]
    public async Task WhenFirstCodeReturns()
    {
        // Zwei Codes aus den Fenstern um jetzt, aber nie der verbrauchte aus der Einrichtung. Mit festen Abständen zu
        // "jetzt" traf "ein Fenster früher" genau ihn, sobald dazwischen ein neues Fenster begonnen hatte.
        var now = Totp.Window();
        var usable = new[] { now + 1, now - 1, now }.Where(w => w != _enrolledWindow).ToArray();
        var (first, second) = (Totp.CodeAt(_key, usable[0]), Totp.CodeAt(_key, usable[1]));
        await SignInWithAppCodeAsync(first);
        (await SecondFactorAsync(second)).EnsureSuccessStatusCode();
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await SignInAsync(_api);
        await TryAgainAsync("erster Code", first);
    }

    [Then("wird jede Schreibweise abgelehnt")]
    public async Task ThenNoneAccepted()
    {
        await Assert.That(string.Join(", ", _acceptedAgain)).IsEqualTo("");
        await AssertSessionAsync(_api, false);
    }

    [When("er die App einrichtet und einen gültigen Code eingibt")]
    public Task WhenEnables() => EnableAsync();

    [When("er bei der Einrichtung einen falschen Code eingibt")]
    public async Task WhenWrongSetupCode()
    {
        await SetupKeyAsync();
        var valid = Enumerable.Range(-3, 7).Select(i => Totp.Code(_key, i)).ToHashSet();
        var wrong = Enumerable.Range(0, 100).Select(i => i.ToString("D6")).First(c => !valid.Contains(c));
        _response = await _api.PostAsync("/api/auth/two-factor/enable", new { code = wrong });
        await Assert.That(_response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [When("er 2FA deaktiviert")]
    public async Task WhenDisables() =>
        (await _api.PostAsync("/api/auth/two-factor/disable", new { })).EnsureSuccessStatusCode();

    [When("er neue Wiederherstellungscodes erzeugt")]
    public async Task WhenRegenerates()
    {
        var fresh = Codes(await JsonAsync(await _api.PostAsync("/api/auth/two-factor/recovery-codes", new { })));
        await Assert.That(fresh.Count).IsEqualTo(10);
        await Assert.That(fresh).DoesNotContain(_recoveryCodes[0]);
    }

    [Then("ist 2FA aktiv")]
    public async Task ThenEnabled() => await Assert.That(await TwoFactorEnabledAsync()).IsTrue();

    [Then("ist 2FA inaktiv")]
    [Then("bleibt 2FA inaktiv")]
    public async Task ThenDisabled() => await Assert.That(await TwoFactorEnabledAsync()).IsFalse();

    [Then("er erhält 10 Wiederherstellungscodes")]
    public async Task ThenTenCodes()
    {
        await Assert.That(_recoveryCodes.Distinct().Count()).IsEqualTo(10);
        await Assert.That(_response!.Headers.CacheControl?.NoStore).IsTrue();
    }

    [Then("er wird über {string} benachrichtigt")]
    public Task ThenNotified(string subject) => Mailbox.WaitForAsync(_address, subject);

    [Then("darf er nach der nächsten Prüfung weitere 2FA-Aktionen ausführen")]
    public async Task ThenStillAllowed()
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        var response = await _api.PostAsync("/api/auth/two-factor/recovery-codes", new { });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private async Task AssertOldRecoveryCodeRejectedAsync()
    {
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await LoginAsync(_api, _address, AccountFixture.Password);
        await SecondFactorAsync(_recoveryCodes[0], recovery: true);
    }

    [Then("ein alter Wiederherstellungscode wirkt nicht mehr")]
    public async Task ThenOldCodeUseless()
    {
        // Ohne 2FA genügt das Passwort; der Codeschritt selbst muss abgelehnt werden.
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        var response = await SecondFactorAsync(_recoveryCodes[0], recovery: true);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await AssertSessionAsync(_api, false);
    }

    [Then("ist ein alter Wiederherstellungscode ungültig")]
    public async Task ThenOldCodeInvalid()
    {
        await AssertOldRecoveryCodeRejectedAsync();
        await AssertSessionAsync(_api, false);
    }

    [Then("stehen weder Schlüssel noch Wiederherstellungscodes im Klartext in der Datenbank")]
    public async Task ThenEncrypted()
    {
        var app = await AppUnderTest.GetAsync();
        await using var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """SELECT t."Value" FROM "AspNetUserTokens" t JOIN "AspNetUsers" u ON u."Id" = t."UserId" WHERE u."Email" = @email""",
            connection);
        command.Parameters.AddWithValue("email", _address);
        var values = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) values.Add(reader.GetString(0));

        await Assert.That(values.Count).IsEqualTo(2);
        foreach (var value in values)
        {
            await Assert.That(value).DoesNotContain(_key);
            await Assert.That(_recoveryCodes.Any(value.Contains)).IsFalse();
        }
    }

    [When("er richtiges Passwort und gültigen Code eingibt")]
    public async Task WhenPasswordAndCode()
    {
        await WhenPasswordOnly();
        _response = await SecondFactorAsync(FreshCode());
    }

    [When("er nur das richtige Passwort eingibt")]
    public async Task WhenPasswordOnly()
    {
        var json = await JsonAsync(await LoginAsync(_api, _address, AccountFixture.Password));
        await Assert.That(json.GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
    }

    [When("er einen Wiederherstellungscode anstelle des App-Codes eingibt")]
    public async Task WhenRecoveryCode()
    {
        await WhenPasswordOnly();
        _response = await SecondFactorAsync(_recoveryCodes[0], recovery: true);
    }

    [Then("beginnt für ihn eine Sitzung")]
    public async Task ThenSession()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await AssertSessionAsync(_api, true);
    }

    [Then("sind keine geschützten Inhalte erreichbar")]
    public async Task ThenNothingReachable()
    {
        await AssertSessionAsync(_api, false);
        await Assert.That((await _api.GetAsync("/api/profile")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("derselbe Wiederherstellungscode wirkt kein zweites Mal")]
    public async Task ThenRecoveryCodeSpent()
    {
        await AssertOldRecoveryCodeRejectedAsync();
        await AssertSessionAsync(_api, false);
    }

    [When("er sich mit einem App-Code anmeldet, abmeldet und denselben Code erneut eingibt")]
    public async Task WhenReplays()
    {
        var code = FreshCode();
        await WhenPasswordOnly();
        (await SecondFactorAsync(code)).EnsureSuccessStatusCode();
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await WhenPasswordOnly();
        await Assert.That((await SecondFactorAsync(code)).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [When("nach richtigem Passwort 5 falsche Codes eingegeben werden")]
    public async Task WhenFiveWrongCodes()
    {
        await WhenPasswordOnly();
        for (var i = 0; i < 5; i++) await SecondFactorAsync("keincode");
    }

    [Then("hilft auch der richtige Code nicht mehr")]
    public async Task ThenLocked()
    {
        await Assert.That((await SecondFactorAsync(FreshCode())).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await AssertSessionAsync(_api, false);
    }

    [When("er das richtige Passwort eingibt, das Passwort zurückgesetzt wird und er dann den App-Code eingibt")]
    public async Task WhenResetBetweenSteps()
    {
        await WhenPasswordOnly();
        using var elsewhere = new ApiClient();
        (await elsewhere.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        var (accountId, token) = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
        (await elsewhere.PostAsync("/api/auth/reset-password", new { accountId, token, password = NewPassword }))
            .EnsureSuccessStatusCode();
        _response = await SecondFactorAsync(FreshCode());
        await Assert.That(_response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [When("das Passwort zurückgesetzt und mit dem neuen angemeldet wird")]
    public async Task WhenResetsPassword()
    {
        (await _api.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        var (accountId, token) = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
        (await _api.PostAsync("/api/auth/reset-password", new { accountId, token, password = NewPassword }))
            .EnsureSuccessStatusCode();
        _response = await LoginAsync(_api, _address, NewPassword);
    }

    [Then("wird weiterhin der zweite Faktor verlangt")]
    public async Task ThenStillSecondFactor()
    {
        await Assert.That((await JsonAsync(_response!)).GetProperty("twoFactorRequired").GetBoolean()).IsTrue();
        await AssertSessionAsync(_api, false);
    }

    [When("er sein Profil abruft")]
    public async Task WhenReadsProfile() => _json = await JsonAsync(await _api.GetAsync("/api/profile"));

    [Then("sieht er seine E-Mail-Adresse und Einstellungen")]
    public async Task ThenProfileShown()
    {
        await Assert.That(_json.GetProperty("email").GetString()).IsEqualTo(_address);
        await Assert.That(_json.GetProperty("language").GetString()).IsEqualTo("de");
        await Assert.That(_json.GetProperty("theme").GetString()).IsEqualTo("system");
    }

    private async Task SaveNameAsync(string name) =>
        _response = await _api.PutAsync("/api/profile/display-name", new { displayName = name });

    [Given("sein Anzeigename ist {string}")]
    [When("er den Anzeigenamen {string} speichert")]
    public async Task SaveName(string name)
    {
        await SaveNameAsync(name);
        _response!.EnsureSuccessStatusCode();
    }

    [When("er mehr als 50 Zeichen speichern will")]
    public Task WhenTooLong() => SaveNameAsync(new string('a', 51));

    [Then("wird die Änderung abgelehnt")]
    public async Task ThenRejected() => await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

    [Then("lautet sein Anzeigename {string}")]
    public async Task ThenName(string name) => await Assert.That(
        (await JsonAsync(await _api.GetAsync("/api/auth/me"))).GetProperty("displayName").GetString()).IsEqualTo(name);

    [Given("im Konto ist Sprache {string} und Theme {string} gespeichert")]
    public async Task GivenPreferences(string language, string theme) =>
        (await _api.PutAsync("/api/profile/preferences", new { language, theme, colorTheme = "aurora" })).EnsureSuccessStatusCode();

    [When("er sich auf einem anderen Gerät anmeldet")]
    public Task WhenOtherDevice() => SignInAsync(_other);

    [Then("liefert das Konto Sprache {string} und Theme {string}")]
    public async Task ThenPreferences(string language, string theme)
    {
        var me = await JsonAsync(await _other.GetAsync("/api/auth/me"));
        await Assert.That(me.GetProperty("language").GetString()).IsEqualTo(language);
        await Assert.That(me.GetProperty("theme").GetString()).IsEqualTo(theme);
    }

    [Then("eine danach ausgelöste Nachricht heißt {string}")]
    public async Task ThenMailLanguage(string subject)
    {
        (await _other.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        await Mailbox.WaitForAsync(_address, subject);
    }

    [Given("er ist auf einem zweiten Gerät angemeldet")]
    public async Task GivenSecondDevice()
    {
        await SignInAsync(_other);
        await AssertSessionAsync(_other, true);
    }

    private async Task ChangeAsync(string currentPassword) => _response = await _api.PostAsync(
        "/api/auth/change-password", new { currentPassword, newPassword = NewPassword });

    [When("er mit richtigem aktuellem ein gültiges neues Passwort setzt")]
    public async Task WhenChanges()
    {
        await ChangeAsync(AccountFixture.Password);
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [When("er mit falschem aktuellem Passwort ein neues setzen will")]
    public Task WhenChangesWithWrongPassword() => ChangeAsync("falsches-passwort");

    [Then("gilt für ihn nur noch das neue Passwort")]
    public async Task ThenOnlyNewPassword()
    {
        using var fresh = new ApiClient();
        await Assert.That((await LoginAsync(fresh, _address, AccountFixture.Password)).StatusCode)
            .IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await LoginAsync(fresh, _address, NewPassword)).StatusCode)
            .IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("die andere Sitzung endet, die aktuelle bleibt")]
    public async Task ThenOtherSessionEnds()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        await AssertSessionAsync(_other, false);
        await AssertSessionAsync(_api, true);
    }

    [Given("die Sicherheitsprüfung wird erst in der ändernden Anfrage fällig")]
    public void GivenRevalidationInsideTheChange() => _api.PauseAfterToken = TimeSpan.FromSeconds(3);

    [Then("bleibt die aktuelle Sitzung auch nach der nächsten Prüfung")]
    public async Task ThenOwnSessionSurvives()
    {
        _api.PauseAfterToken = TimeSpan.Zero;
        await Task.Delay(TimeSpan.FromSeconds(4));
        await AssertSessionAsync(_api, true);
    }

    [Then("bleibt sein altes Passwort gültig")]
    public async Task ThenOldStillValid()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        using var fresh = new ApiClient();
        await Assert.That((await LoginAsync(fresh, _address, AccountFixture.Password)).StatusCode)
            .IsEqualTo(HttpStatusCode.NoContent);
    }

    public void Dispose()
    {
        _api.Dispose();
        _other.Dispose();
    }
}
