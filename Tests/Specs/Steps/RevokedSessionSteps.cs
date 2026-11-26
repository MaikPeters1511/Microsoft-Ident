using System.Diagnostics;
using System.Net;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class RevokedSessionSteps : IDisposable
{
    private readonly ApiClient _stale = new();
    private readonly ApiClient _owner = new();
    private readonly string _address = AccountFixture.NewAddress();
    private (string AccountId, string Token) _link;
    private readonly List<(string Path, HttpStatusCode Status)> _results = [];
    private TimeSpan _elapsed;

    [Given("eine frische Sitzung und ein bereitliegender Wiederherstellungslink")]
    public async Task GivenSessionAndLink()
    {
        await AccountFixture.CreateConfirmedAsync(_stale, _address);
        (await _owner.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        _link = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
        (await _stale.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
    }

    [When("das Passwort zurückgesetzt wird und die alte Sitzung sofort Änderungen versucht")]
    public async Task WhenResetAndStaleSessionActs()
    {
        var watch = Stopwatch.StartNew();
        (await _owner.PostAsync("/api/auth/reset-password", new
        {
            accountId = _link.AccountId, token = _link.Token, password = "ein-neues-langes-passwort",
        })).EnsureSuccessStatusCode();
        foreach (var path in new[] { "/api/auth/two-factor/setup", "/api/auth/passkeys/creation-options" })
            _results.Add((path, (await _stale.PostAsync(path, new { })).StatusCode));
        _results.Add(("profile", (await _stale.PutAsync("/api/profile/display-name", new { displayName = "Alt" })).StatusCode));
        _elapsed = watch.Elapsed;
    }

    [Then("wird jede dieser Änderungen als nicht angemeldet abgelehnt")]
    public async Task ThenAllRefused()
    {
        await Assert.That(string.Join(", ", _results.Where(r => r.Status != HttpStatusCode.Unauthorized))).IsEqualTo("");
        // Im Testlauf wird alle 2 s ohnehin geprüft. Dauerte es länger, hätte dieses Scenario nichts bewiesen.
        await Assert.That(_elapsed).IsLessThan(TimeSpan.FromSeconds(2));
    }

    [Then("die alte Sitzung bleibt auch später ungültig")]
    public async Task ThenStaysInvalid()
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        await Assert.That((await _stale.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    public void Dispose()
    {
        _stale.Dispose();
        _owner.Dispose();
    }
}
