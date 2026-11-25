using System.Net;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class InputSteps : IDisposable
{
    private readonly ApiClient _api = new();
    private readonly List<(HttpStatusCode Status, bool InvalidLink)> _results = [];

    [When("Bestätigung und Zurücksetzen mit einer Kennung samt Nullzeichen aufgerufen werden")]
    public async Task WhenCalled()
    {
        foreach (var path in new[] { "/api/auth/confirm-email", "/api/auth/reset-password" })
        {
            var response = await _api.PostAsync(path,
                new { accountId = "a\0b", token = "t", password = AccountFixture.Password });
            _results.Add((response.StatusCode, (await response.Content.ReadAsStringAsync()).Contains("token.invalid")));
        }
    }

    [Then("gelten beide Links als ungültig")]
    public async Task ThenInvalid() => await Assert.That(
        string.Join(", ", _results)).IsEqualTo("(BadRequest, True), (BadRequest, True)");

    public void Dispose() => _api.Dispose();
}
