using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class AdminSteps : IDisposable
{
    private const string Users = "/api/admin/users";

    private readonly List<Actor> _created = [];
    private readonly List<(Actor First, Actor Second)> _pairs = [];
    private readonly List<(HttpStatusCode First, HttpStatusCode Second)> _pairResults = [];
    private readonly List<(HttpStatusCode Status, string? Code)> _refusals = [];
    private Actor _admin = null!;
    private Actor _target = null!;
    private HttpResponseMessage? _response;
    private JsonElement _json;
    private string _marker = "";

    private Actor NewActor()
    {
        var actor = new Actor();
        _created.Add(actor);
        return actor;
    }

    private async Task<Actor> NewAdminAsync()
    {
        var actor = await AdminFixture.NewAdministratorAsync();
        _created.Add(actor);
        return actor;
    }

    private async Task AdminAndTargetAsync(bool confirmed = true)
    {
        _admin = await NewAdminAsync();
        _target = NewActor();
        if (confirmed) await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        else await AccountFixture.CreateUnconfirmedAsync(_target.Api, _target.Address);
        _target.Id = await AdminFixture.IdOfAsync(_admin.Api, _target.Address);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return body.Length == 0 ? null
            : JsonSerializer.Deserialize<JsonElement>(body).TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private Task<HttpResponseMessage> ActAsync(string action, string targetId, Actor? by = null) =>
        action == "grant" ? (by ?? _admin).Api.PutAsync($"{Users}/{targetId}/administrator", new { })
        : action == "revoke" ? (by ?? _admin).Api.DeleteAsync($"{Users}/{targetId}/administrator")
        : (by ?? _admin).Api.PostAsync($"{Users}/{targetId}/{action}", new { });

    private async Task SucceedsAsync(string action) =>
        await Assert.That((await ActAsync(action, _target.Id)).StatusCode).IsEqualTo(HttpStatusCode.NoContent);

    private async Task<JsonElement> DetailsAsync(string id) => await JsonAsync(await _admin.Api.GetAsync($"{Users}/{id}"));

    private static List<string> RolesOf(JsonElement element) =>
        [.. element.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!)];

    private static async Task EnableTwoFactorAsync(Actor actor)
    {
        var key = (await JsonAsync(await actor.Api.PostAsync("/api/auth/two-factor/setup", new { })))
            .GetProperty("sharedKey").GetString()!;
        (await actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.Code(key) })).EnsureSuccessStatusCode();
    }

    [Given("ein neu bestätigtes Konto ohne besondere Rechte")]
    public async Task GivenPlainAccount()
    {
        _target = NewActor();
        await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        await _target.SignInWithPasswordAsync();
    }

    [Then("besitzt es nur die Rolle {string}")]
    public async Task ThenOnlyRole(string role) =>
        await Assert.That(RolesOf(await JsonAsync(await _target.Api.GetAsync("/api/auth/me")))).IsEquivalentTo([role]);

    [Given("das konfigurierte Konto wurde mit zweitem Faktor eingerichtet und die Anwendung neu gestartet")]
    public async Task GivenInitial() => _admin = await AdminFixture.InitialAsync();

    [Then("besitzt der erste Administrator die Rollen {string} und {string}")]
    public async Task ThenInitialRoles(string first, string second) =>
        await Assert.That(await AdminFixture.AsInitialAsync(async initial =>
            RolesOf(await JsonAsync(await initial.Api.GetAsync("/api/auth/me"))))).IsEquivalentTo([first, second]);

    [Then("erhält der erste Administrator die Nachricht {string} mit seinen Anmeldeverfahren")]
    public async Task ThenInitialMail(string subject)
    {
        var mail = (await Mailbox.WaitForAsync(AdminFixture.InitialAddress, subject)).First();
        var text = await Mailbox.TextAsync(mail.ID);
        await Assert.That(text).Contains("Passkeys: 1 (hinzugefügt am ");
        await Assert.That(text).Contains("2FA per Authenticator-App: nicht aktiv");
    }

    [Then("die Vergabe durch die Anwendung ist protokolliert")]
    public async Task ThenBootstrapAudited() =>
        await Assert.That((await AdminFixture.AuditAsync(_admin.Id))
            .Contains((null, "GrantAdministrator"))).IsTrue();

    [Given("ein stark angemeldetes Konto ohne Admin-Rolle")]
    public async Task GivenStrongNonAdmin()
    {
        _admin = NewActor();
        await _admin.SetUpAsync();
    }

    [Given("ein nur mit Passwort angemeldeter Administrator")]
    public async Task GivenWeakAdmin()
    {
        _admin = await NewAdminAsync();
        (await _admin.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _admin.SignInWithPasswordAsync();
    }

    [When("es die Kontosuche aufruft")]
    [When("er die Kontosuche aufruft")]
    public async Task WhenSearchesAll() =>
        _response = await _admin.Api.PostAsync($"{Users}/search", new { search = "", page = 1 });

    [Then("wird der Zugriff ohne Daten verweigert")]
    public async Task ThenForbiddenEmpty()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await _response.Content.ReadAsStringAsync()).DoesNotContain("@");
    }

    [Then("wird er zur starken Anmeldung aufgefordert")]
    public async Task ThenNeedsStrong()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await CodeAsync(_response)).IsEqualTo("admin.strong_authentication_required");
    }

    [Given("zwei angemeldete Administratoren")]
    public async Task GivenTwoAdmins()
    {
        _admin = await NewAdminAsync();
        _target = await NewAdminAsync();
    }

    [When("der erste dem zweiten die Rolle entzieht")]
    public Task WhenRevokes() => SucceedsAsync("revoke");

    [Then("erhält der zweite sofort keinen Admin-Zugriff mehr")]
    public async Task ThenRevoked()
    {
        var response = await _target.Api.PostAsync($"{Users}/search", new { });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That((await _target.Api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Given("ein Administrator und {int} Konten mit gemeinsamem Namensteil")]
    public async Task GivenManyAccounts(int count)
    {
        _admin = await NewAdminAsync();
        _marker = $"liste{Guid.NewGuid():N}";
        using var visitor = new ApiClient();
        for (var i = 0; i < count; i++)
            await AccountFixture.CreateUnconfirmedAsync(visitor, $"{_marker}-{i:00}@example.test");
    }

    private async Task<JsonElement> SearchAsync(string search, int page) =>
        await JsonAsync(await _admin.Api.PostAsync($"{Users}/search", new { search, page }));

    [When("er nach diesem Namensteil sucht")]
    public async Task WhenSearches() => _json = await SearchAsync(_marker.ToUpperInvariant(), 1);

    [Then("sieht er {int} Konten auf der ersten und {int} Konto auf der zweiten Seite")]
    public async Task ThenPaged(int first, int second)
    {
        await Assert.That(_json.GetProperty("items").GetArrayLength()).IsEqualTo(first);
        await Assert.That(_json.GetProperty("total").GetInt32()).IsEqualTo(first + second);
        await Assert.That((await SearchAsync(_marker, 2)).GetProperty("items").GetArrayLength()).IsEqualTo(second);
    }

    [Then("Platzhalterzeichen in der Suche finden nichts zusätzlich")]
    public async Task ThenNoWildcards()
    {
        foreach (var search in new[] { $"%{_marker}", $"{_marker}_0", $@"{_marker}\" })
            await Assert.That((await SearchAsync(search, 1)).GetProperty("total").GetInt32()).IsEqualTo(0);
    }

    [Given("ein Administrator und ein Konto mit 2FA und Passkey")]
    public async Task GivenRichAccount()
    {
        _admin = await NewAdminAsync();
        _target = NewActor();
        await AccountFixture.CreateConfirmedAsync(_target.Api, _target.Address);
        await _target.SignInWithPasswordAsync();
        await _target.AddPasskeyAsync();
        await EnableTwoFactorAsync(_target);
        _target.Id = await AdminFixture.IdOfAsync(_admin.Api, _target.Address);
    }

    [When("er das Konto öffnet")]
    public async Task WhenOpens() => _json = await DetailsAsync(_target.Id);

    [Then("sieht er Status und Rollen, aber keine Geheimnisse")]
    public async Task ThenNoSecrets()
    {
        // Positivliste: Jedes zusätzliche Feld muss bewusst hier aufgenommen werden.
        await Assert.That(_json.EnumerateObject().Select(p => p.Name).Order()).IsEquivalentTo(new[]
        {
            "id", "email", "displayName", "confirmed", "roles", "twoFactorEnabled", "passkeyCount",
            "blockedAt", "lockedOutUntil",
        }.Order());
        await Assert.That(_json.GetProperty("twoFactorEnabled").GetBoolean()).IsTrue();
        await Assert.That(_json.GetProperty("passkeyCount").GetInt32()).IsEqualTo(1);
        await Assert.That(RolesOf(_json)).IsEquivalentTo(["User"]);
    }

    [Given("ein Administrator und ein bestätigtes Zielkonto")]
    public Task GivenTarget() => AdminAndTargetAsync();

    [Given("ein Administrator und ein unbestätigtes Zielkonto")]
    public Task GivenUnconfirmedTarget() => AdminAndTargetAsync(confirmed: false);

    [Given("ein Administrator und ein angemeldetes Zielkonto mit Passkey")]
    public async Task GivenSignedInTarget()
    {
        await AdminAndTargetAsync();
        await _target.SignInWithPasswordAsync();
        await _target.AddPasskeyAsync();
    }

    [Given("ein Administrator und ein gesperrtes Zielkonto")]
    public async Task GivenBlockedTarget()
    {
        await AdminAndTargetAsync();
        await SucceedsAsync("block");
    }

    [Given("ein Administrator und ein gesperrtes Zielkonto mit automatischer Sperre")]
    public async Task GivenBlockedAndLockedTarget()
    {
        await AdminAndTargetAsync();
        for (var i = 0; i < 5; i++)
            await _target.Api.PostAsync("/api/auth/login", new { email = _target.Address, password = "falsches-passwort" });
        await SucceedsAsync("block");
        await Assert.That((await DetailsAsync(_target.Id)).GetProperty("lockedOutUntil").ValueKind)
            .IsEqualTo(JsonValueKind.String);
    }

    [Given("ein Administrator und ein angemeldetes Zielkonto mit 2FA")]
    public async Task GivenTargetWith2Fa()
    {
        await AdminAndTargetAsync();
        await _target.SignInWithPasswordAsync();
        await EnableTwoFactorAsync(_target);
    }

    [When("er dem Zielkonto die Administratorrolle gibt")]
    public Task WhenGrants() => SucceedsAsync("grant");

    [When("er das Zielkonto sperrt")]
    public Task WhenBlocks() => SucceedsAsync("block");

    [When("er das Zielkonto entsperrt und sich dabei der Sitzungsstand ändert")]
    public async Task WhenUnblocksWithNewStamp()
    {
        var before = await AdminFixture.SecurityStampAsync(_target.Id);
        await SucceedsAsync("unblock");
        await Assert.That(await AdminFixture.SecurityStampAsync(_target.Id)).IsNotEqualTo(before);
    }

    [When("er das Zielkonto entsperrt")]
    public Task WhenUnblocks() => SucceedsAsync("unblock");

    [When("er die 2FA des Zielkontos zurücksetzt")]
    public Task WhenResets2Fa() => SucceedsAsync("reset-two-factor");

    [When("er die Bestätigung erneut senden lässt")]
    public Task WhenResends() => SucceedsAsync("resend-confirmation");

    [Then("besitzt das Zielkonto die Rolle {string}")]
    public async Task ThenTargetRole(string role) =>
        await Assert.That(RolesOf(await DetailsAsync(_target.Id)).Contains(role)).IsTrue();

    [Then("die Aktion {string} ist mit Akteur und Ziel protokolliert")]
    public async Task ThenAudited(string action) =>
        await Assert.That(await AdminFixture.AuditAsync(_target.Id)).IsEquivalentTo([((string?)_admin.Id, action)]);

    [Then("das Zielkonto erhält die Nachricht {string}")]
    public Task ThenTargetMail(string subject) => Mailbox.WaitForAsync(_target.Address, subject);

    // Im Testlauf prüft die API Sitzungen alle 2 s; die Vorgabe von 1 min deckt ein Konfigurationstest ab.
    [Then("endet die Sitzung des Zielkontos")]
    public async Task ThenTargetSessionEnds()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        await Assert.That((await _target.Api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("weder Passwort noch Passkey ermöglichen dem Zielkonto eine Anmeldung")]
    public async Task ThenNoSignIn()
    {
        var password = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = AccountFixture.Password });
        await Assert.That(password.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(await CodeAsync(password)).IsEqualTo("credentials.invalid");
        await Assert.That((await _target.TryPasskeySignInAsync()).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [When("das Passwort des Zielkontos zurückgesetzt wird")]
    public async Task WhenTargetRecovers()
    {
        (await _target.Api.PostAsync("/api/auth/forgot-password", new { email = _target.Address }))
            .EnsureSuccessStatusCode();
        var (accountId, token) = await AccountFixture.LinkAsync(_target.Address, "Passwort zurücksetzen", "reset-password");
        (await _target.Api.PostAsync("/api/auth/reset-password",
            new { accountId, token, password = "ein-neues-langes-passwort" })).EnsureSuccessStatusCode();
    }

    [Then("bleibt das Zielkonto gesperrt")]
    public async Task ThenStillBlocked()
    {
        var response = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = "ein-neues-langes-passwort" });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await DetailsAsync(_target.Id)).GetProperty("blockedAt").ValueKind)
            .IsEqualTo(JsonValueKind.String);
    }

    [Then("kann sich das Zielkonto wieder mit Passwort anmelden")]
    public async Task ThenTargetSignsIn()
    {
        var response = await _target.Api.PostAsync("/api/auth/login",
            new { email = _target.Address, password = AccountFixture.Password });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Then("sind 2FA und Wiederherstellungscodes des Zielkontos entfernt")]
    public async Task ThenNo2Fa()
    {
        await Task.Delay(TimeSpan.FromSeconds(4));
        using var fresh = new ApiClient();
        (await fresh.PostAsync("/api/auth/login", new { email = _target.Address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        var status = await JsonAsync(await fresh.GetAsync("/api/auth/two-factor"));
        await Assert.That(status.GetProperty("enabled").GetBoolean()).IsFalse();
        await Assert.That(status.GetProperty("recoveryCodesLeft").GetInt32()).IsEqualTo(0);
    }

    [Given("ein angemeldeter Administrator mit 2FA")]
    public async Task GivenAdminWith2Fa()
    {
        _admin = await NewAdminAsync();
        await EnableTwoFactorAsync(_admin);
    }

    [When("er sich selbst sperren, die Rolle entziehen und die 2FA zurücksetzen will")]
    public async Task WhenActsOnSelf()
    {
        foreach (var action in new[] { "block", "revoke", "reset-two-factor" })
        {
            var response = await ActAsync(action, _admin.Id);
            _refusals.Add((response.StatusCode, await CodeAsync(response)));
        }
    }

    [Then("wird jede dieser Aktionen abgelehnt")]
    public async Task ThenAllRefused()
    {
        await Assert.That(_refusals.All(r => r == (HttpStatusCode.Conflict, "admin.self"))).IsTrue();
        await Assert.That(_refusals.Count).IsEqualTo(3);
        var details = await DetailsAsync(_admin.Id);
        await Assert.That(RolesOf(details).Contains("Administrator")).IsTrue();
        await Assert.That(details.GetProperty("twoFactorEnabled").GetBoolean()).IsTrue();
    }

    [Given("{int} Paare angemeldeter Administratoren")]
    public async Task GivenPairs(int count)
    {
        for (var i = 0; i < count; i++) _pairs.Add((await NewAdminAsync(), await NewAdminAsync()));
    }

    [When("sich in jedem Paar beide gleichzeitig die Rolle entziehen")]
    public async Task WhenRevokeEachOther()
    {
        foreach (var (first, second) in _pairs)
        {
            // Erst Token holen, dann gemeinsam senden. Ohne diese Ausrichtung überschneiden sich die Anfragen
            // nicht verlässlich, und das Scenario bliebe auch ohne die Sperre grün.
            first.Api.PauseAfterToken = second.Api.PauseAfterToken = TimeSpan.FromMilliseconds(300);
            var responses = await Task.WhenAll(
                ActAsync("revoke", second.Id, by: first), ActAsync("revoke", first.Id, by: second));
            _pairResults.Add((responses[0].StatusCode, responses[1].StatusCode));
        }
    }

    [Then("bleibt in jedem Paar genau ein Administrator")]
    public async Task ThenOneRemains()
    {
        for (var i = 0; i < _pairs.Count; i++)
        {
            var (a, b) = _pairResults[i];
            await Assert.That(new[] { a, b }.Order()).IsEquivalentTo(
                new[] { HttpStatusCode.NoContent, HttpStatusCode.Forbidden }.Order());
            var (first, second) = _pairs[i];
            var remaining = await AdminFixture.AsInitialAsync(async initial =>
            {
                var count = 0;
                foreach (var actor in new[] { first, second })
                    if (RolesOf(await JsonAsync(await initial.Api.GetAsync($"{Users}/{actor.Id}"))).Contains("Administrator"))
                        count++;
                return count;
            });
            await Assert.That(remaining).IsEqualTo(1);
        }
    }

    [When("er dem Zielkonto ohne zweiten Faktor die Rolle geben will")]
    public async Task WhenGrantsWithoutFactor() => _response = await ActAsync("grant", _target.Id);

    [Then("wird die Aktion mit dem Grund {string} abgelehnt")]
    public async Task ThenRefusedBecause(string code)
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That(await CodeAsync(_response)).IsEqualTo(code);
    }

    [Then("die Beförderungsnachricht nennt 1 Passkey und keine 2FA")]
    public async Task ThenGrantMailListsFactors()
    {
        var mail = (await Mailbox.WaitForAsync(_target.Address, "Du bist jetzt Administrator")).First();
        var text = await Mailbox.TextAsync(mail.ID);
        await Assert.That(text).Contains("Passkeys: 1 (hinzugefügt am ");
        await Assert.That(text).Contains("2FA per Authenticator-App: nicht aktiv");
        await Assert.That(text).DoesNotContain("Passkey 1"); // der frei wählbare Name
    }

    [Given("ein Administrator und ein anderer Administrator nur mit 2FA")]
    public async Task GivenAdminWithTwoFactorOnly()
    {
        _admin = await NewAdminAsync();
        _target = await NewAdminAsync();
        await EnableTwoFactorAsync(_target);
        var passkeys = await JsonAsync(await _target.Api.GetAsync("/api/auth/passkeys"));
        (await _target.Api.DeleteAsync($"/api/auth/passkeys/{passkeys[0].GetProperty("id").GetString()}"))
            .EnsureSuccessStatusCode();
    }

    [When("er dessen 2FA zurücksetzen will")]
    public async Task WhenResetsOtherAdmin() => _response = await ActAsync("reset-two-factor", _target.Id);

    [Then("nach dem Entzug der Rolle gelingt das Zurücksetzen")]
    public async Task ThenResetAfterRevoke()
    {
        await SucceedsAsync("revoke");
        await SucceedsAsync("reset-two-factor");
        await Assert.That((await DetailsAsync(_target.Id)).GetProperty("twoFactorEnabled").GetBoolean()).IsFalse();
    }

    [Then("erhält das Zielkonto eine zweite Bestätigungsnachricht")]
    public Task ThenSecondConfirmation() =>
        Mailbox.WaitForAsync(_target.Address, AccountFixture.ConfirmationSubject, count: 2);

    public void Dispose() => _created.ForEach(a => a.Dispose());
}
