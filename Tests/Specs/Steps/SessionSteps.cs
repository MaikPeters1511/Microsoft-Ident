using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class SessionSteps : IDisposable
{
    private const string NewPassword = "ein-neues-langes-passwort";
    private const string ResetSubject = "Passwort zurücksetzen";

    private readonly ApiClient _api = new();
    private readonly string _address = AccountFixture.NewAddress();

    /// <summary>Adresse des Kontos in diesem Scenario.</summary>
    public string Address => _address;
    private HttpResponseMessage? _response;
    private (HttpStatusCode, string) _first;
    private (HttpStatusCode, string) _second;
    private (string AccountId, string Token) _resetLink;

    private Task<HttpResponseMessage> SignInAsync(string password, string? email = null, ApiClient? client = null) =>
        (client ?? _api).PostAsync("/api/auth/login", new { email = email ?? _address, password });

    private async Task AssertSessionAsync(bool expected)
    {
        var me = await _api.GetAsync("/api/auth/me");
        await Assert.That(me.StatusCode).IsEqualTo(expected ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
    }

    // Die traceId unterscheidet sich je Anfrage; verglichen wird, was ein Angreifer deuten könnte.
    private static async Task<(HttpStatusCode, string)> FeedbackAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (body.Length == 0) return (response.StatusCode, "");
        var json = JsonSerializer.Deserialize<JsonElement>(body);
        return (response.StatusCode,
            $"{json.GetProperty("status")}|{json.GetProperty("title")}|{json.GetProperty("code")}");
    }

    private async Task RequestResetAsync(string email) =>
        (await _api.PostAsync("/api/auth/forgot-password", new { email })).EnsureSuccessStatusCode();

    private Task<HttpResponseMessage> ResetAsync(string password) => _api.PostAsync("/api/auth/reset-password",
        new { accountId = _resetLink.AccountId, token = _resetLink.Token, password });

    private async Task CreateResetLinkAsync()
    {
        await RequestResetAsync(_address);
        _resetLink = await AccountFixture.LinkAsync(_address, ResetSubject, "reset-password");
    }

    [Given("ein bestätigtes Konto")]
    public Task GivenConfirmed() => AccountFixture.CreateConfirmedAsync(_api, _address);

    [Given("ein unbestätigtes Konto")]
    public Task GivenUnconfirmed() => AccountFixture.CreateUnconfirmedAsync(_api, _address);

    [Given("5 Fehlversuche in Folge für ein Konto")]
    public async Task GivenFiveFailures()
    {
        await GivenConfirmed();
        for (var i = 0; i < 5; i++) await SignInAsync("falsches-passwort");
    }

    [When("der Inhaber sich mit richtigem Passwort anmeldet")]
    [When("innerhalb von 15 Minuten das richtige Passwort eingegeben wird")]
    public async Task WhenSignsIn() => _response = await SignInAsync(AccountFixture.Password);

    [When("jemand sich mit unbekannter Adresse oder falschem Passwort anmeldet")]
    public async Task WhenWrongCredentials()
    {
        _first = await FeedbackAsync(await SignInAsync(AccountFixture.Password, AccountFixture.NewAddress()));
        _second = await FeedbackAsync(await SignInAsync("falsches-passwort"));
    }

    [Then("beginnt eine Sitzung")]
    public async Task ThenSession()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await AssertSessionAsync(true);
    }

    [Then("beginnt keine Sitzung")]
    public Task ThenNoSession() => AssertSessionAsync(false);

    [Then("die Fehlermeldung ist in beiden Fällen gleich")]
    public async Task ThenSameError()
    {
        await Assert.That(_first).IsEqualTo(_second);
        await Assert.That(_first.Item1).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("die Rückmeldung ist dieselbe wie bei falschen Zugangsdaten")]
    public async Task ThenSameAsWrongCredentials()
    {
        var unconfirmed = await FeedbackAsync(_response!);
        await Assert.That(unconfirmed).IsEqualTo(await FeedbackAsync(await SignInAsync("falsches-passwort")));
        await Assert.That(unconfirmed.Item1).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    private readonly string _freeAddress = AccountFixture.NewAddress();
    private readonly List<string> _freeFeedback = [];
    private readonly List<string> _takenFeedback = [];

    [Given("eine freie und eine bereits registrierte Adresse")]
    public Task GivenFreeAndTaken() => GivenConfirmed();

    // Der Angriff aus dem Security-Review: Er braucht keine Zeitmessung, nur die beiden Antworten.
    [When("jemand beide mit einem selbst gewählten Passwort registriert und sich damit anmeldet")]
    public async Task WhenAttackerRegistersAndSignsIn()
    {
        const string chosen = "selbst-gewaehltes-passwort";
        foreach (var (address, feedback) in new[] { (_freeAddress, _freeFeedback), (_address, _takenFeedback) })
        {
            using var attacker = new ApiClient();
            var registration = await attacker.PostAsync("/api/auth/register",
                new { email = address, password = chosen, language = "de", theme = "system" });
            feedback.Add($"{(int)registration.StatusCode}|{await registration.Content.ReadAsStringAsync()}");
            feedback.Add((await FeedbackAsync(await SignInAsync(chosen, address, attacker))).ToString());
        }
    }

    [Then("sind alle Rückmeldungen für beide Adressen gleich")]
    public async Task ThenIndistinguishable() =>
        await Assert.That(string.Join(" / ", _freeFeedback)).IsEqualTo(string.Join(" / ", _takenFeedback));

    [Then("der Inhaber wird per Nachricht über die Sperre informiert")]
    public async Task ThenLockoutMail()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        var mails = await Mailbox.WaitForAsync(_address, "Dein Konto ist vorübergehend gesperrt");
        await Assert.That(mails.Count).IsEqualTo(1);
    }

    [Given("keine Sitzung")]
    public void GivenNoSession() { }

    [When("ein Besucher die Profildaten abruft")]
    public async Task WhenVisitorReadsProfile() => _response = await _api.GetAsync("/api/auth/me");

    [Then("werden keine Kontodaten ausgeliefert")]
    public async Task ThenNoData()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await _response.Content.ReadAsStringAsync()).DoesNotContain("@");
        await Assert.That(_response.Headers.Location).IsNull();
    }

    [Given("eine gültige Sitzung")]
    public async Task GivenSession()
    {
        await GivenConfirmed();
        (await SignInAsync(AccountFixture.Password)).EnsureSuccessStatusCode();
        await AssertSessionAsync(true);
    }

    [When("der Inhaber sich abmeldet")]
    public async Task WhenSignsOut() =>
        (await _api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();

    [Then("sind geschützte Inhalte nicht mehr erreichbar")]
    public Task ThenProtected() => AssertSessionAsync(false);

    [When("jemand für eine unbekannte und für diese Adresse die Wiederherstellung anfordert")]
    public async Task WhenRequestsBoth()
    {
        var unknown = await _api.PostAsync("/api/auth/forgot-password", new { email = $"unknown-{_address}" });
        var known = await _api.PostAsync("/api/auth/forgot-password", new { email = _address });
        _first = (unknown.StatusCode, await unknown.Content.ReadAsStringAsync());
        _second = (known.StatusCode, await known.Content.ReadAsStringAsync());
    }

    private readonly List<(System.Net.HttpStatusCode Status, string Body)> _repeated = [];

    [When("fünfmal nacheinander die Wiederherstellung für seine Adresse angefordert wird")]
    public async Task WhenRequestsFiveTimes()
    {
        for (var i = 0; i < 5; i++)
        {
            using var response = await _api.PostAsync("/api/auth/forgot-password", new { email = _address });
            _repeated.Add((response.StatusCode, await response.Content.ReadAsStringAsync()));
        }
    }

    [Then("ist jede der fünf Antworten gleich")]
    public async Task ThenFiveEqual()
    {
        await Assert.That(_repeated.Count).IsEqualTo(5);
        await Assert.That(_repeated.Distinct().Single().Status).IsEqualTo(System.Net.HttpStatusCode.Accepted);
    }

    [Then("das Konto erhält drei Nachrichten")]
    public async Task ThenThreeMails()
    {
        await Mailbox.WaitForAsync(_address, "Passwort zurücksetzen", count: 3);
        await Task.Delay(TimeSpan.FromSeconds(3)); // Zeit für eine vierte, die es nicht geben darf
        await Assert.That((await Mailbox.ForAsync(_address)).Count(m => m.Subject == "Passwort zurücksetzen"))
            .IsEqualTo(3);
    }

    [Then("ist die Rückmeldung gleich")]
    public async Task ThenSameFeedback() => await Assert.That(_first).IsEqualTo(_second);

    [Then("nur das vorhandene Konto erhält einen Link")]
    public async Task ThenOnlyKnownGetsLink()
    {
        await AccountFixture.LinkAsync(_address, ResetSubject, "reset-password");
        await Task.Delay(TimeSpan.FromSeconds(2));
        await Assert.That(await Mailbox.ForAsync($"unknown-{_address}")).IsEmpty();
    }

    [Given("eine gültige Sitzung und ein gültiger Wiederherstellungslink")]
    public async Task GivenSessionAndLink()
    {
        await GivenSession();
        await CreateResetLinkAsync();
    }

    [When("der Inhaber ein gültiges neues Passwort setzt")]
    public async Task WhenResets()
    {
        using var other = new ApiClient();
        _response = await other.PostAsync("/api/auth/reset-password",
            new { accountId = _resetLink.AccountId, token = _resetLink.Token, password = NewPassword });
        await Assert.That(_response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("gilt nur noch das neue Passwort")]
    public async Task ThenOnlyNewPassword()
    {
        using var other = new ApiClient();
        await Assert.That((await SignInAsync(AccountFixture.Password, client: other)).StatusCode)
            .IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await SignInAsync(NewPassword, client: other)).StatusCode)
            .IsEqualTo(HttpStatusCode.NoContent);
    }

    // Im Testlauf prüft die API den Security Stamp alle 2 s; die Vorgabe von 1 min deckt ein Konfigurationstest ab.
    [Then("bestehende Sitzungen enden")]
    public async Task ThenSessionsEnd()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        await AssertSessionAsync(false);
    }

    [Then("der Inhaber wird benachrichtigt")]
    public Task ThenNotified() => Mailbox.WaitForAsync(_address, "Dein Passwort wurde geändert");

    [Given("ein unbestätigtes Konto, das eine fremde Person angelegt hat")]
    public Task GivenStrangersAccount() => GivenUnconfirmed();

    [When("der Inhaber der Adresse das Passwort zurücksetzt")]
    public async Task WhenOwnerRecovers()
    {
        await CreateResetLinkAsync();
        (await ResetAsync(NewPassword)).EnsureSuccessStatusCode();
    }

    [Then("ist das Konto bestätigt und nur sein neues Passwort gilt")]
    public async Task ThenOwnerHasTheAccount()
    {
        await Assert.That((await SignInAsync(AccountFixture.Password)).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await SignInAsync(NewPassword)).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Given("ein bereits verwendeter Wiederherstellungslink")]
    public async Task GivenUsedLink()
    {
        await GivenConfirmed();
        await CreateResetLinkAsync();
        (await ResetAsync(NewPassword)).EnsureSuccessStatusCode();
    }

    [When("der Link erneut benutzt wird")]
    public async Task WhenReuses() => _response = await ResetAsync("noch-ein-anderes-passwort");

    [Then("bleibt das Passwort unverändert")]
    public async Task ThenUnchanged()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That((await SignInAsync(NewPassword)).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    public void Dispose() => _api.Dispose();
}
