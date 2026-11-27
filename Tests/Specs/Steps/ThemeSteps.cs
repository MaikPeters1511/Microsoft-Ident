using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class ThemeSteps : IDisposable
{
    private readonly string _address = AccountFixture.NewAddress();
    private readonly ApiClient _first = new();
    private ApiClient _current;
    private ApiClient? _second;
    private HttpResponseMessage? _response;

    public ThemeSteps() => _current = _first;

    private async Task SignInAsync(ApiClient client) => (await client.PostAsync("/api/auth/login",
        new { email = _address, password = AccountFixture.Password })).EnsureSuccessStatusCode();

    private Task<HttpResponseMessage> SaveAsync(string colorTheme) =>
        _first.PutAsync("/api/profile/preferences", new { language = "de", theme = "dark", colorTheme });

    private async Task RegisterAndSignInAsync(object registration)
    {
        (await _first.PostAsync("/api/auth/register", registration)).EnsureSuccessStatusCode();
        var (accountId, token) =
            await AccountFixture.LinkAsync(_address, AccountFixture.ConfirmationSubject, "confirm-email");
        (await _first.PostAsync("/api/auth/confirm-email",
            new { accountId, token, password = AccountFixture.Password })).EnsureSuccessStatusCode();
        await SignInAsync(_first);
    }

    [Given("ein angemeldeter Inhaber wählt das Theme {string}")]
    public async Task GivenChosen(string colorTheme)
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        (await SaveAsync(colorTheme)).EnsureSuccessStatusCode();
    }

    [When("der Inhaber sich auf einem anderen Gerät anmeldet")]
    public async Task WhenOtherDevice()
    {
        _current = _second = new ApiClient();
        await SignInAsync(_second);
    }

    [When("ein Besucher sich mit aktivem Theme {string} registriert, bestätigt und anmeldet")]
    public Task WhenRegistersWith(string colorTheme) => RegisterAndSignInAsync(
        new { email = _address, password = AccountFixture.Password, language = "de", theme = "system", colorTheme });

    [When("ein Besucher sich ohne Angabe eines Themes registriert, bestätigt und anmeldet")]
    public Task WhenRegistersWithout() => RegisterAndSignInAsync(
        new { email = _address, password = AccountFixture.Password, language = "de", theme = "system" });

    [When("für sein Konto das Theme {string} gespeichert werden soll")]
    public async Task WhenSavesUnknown(string colorTheme) => _response = await SaveAsync(colorTheme);

    [Then("nennt sein Konto das Theme {string}")]
    public async Task ThenAccountNames(string expected)
    {
        foreach (var path in new[] { "/api/auth/me", "/api/profile" })
        {
            var response = await _current.GetAsync(path);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            await Assert.That(json.GetProperty("colorTheme").GetString()).IsEqualTo(expected);
        }
    }

    [Then("wird dies als ungültige Einstellung abgelehnt")]
    public async Task ThenRefused()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await _response.Content.ReadAsStringAsync()).Contains("preferences.invalid");
    }

    public void Dispose()
    {
        _first.Dispose();
        _second?.Dispose();
    }
}
