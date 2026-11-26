using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using App.Specs.Support;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed partial class RegistrationSteps : IDisposable
{
    private const string Password = "ein-langes-passwort";
    private const string ConfirmationSubject = "Bitte bestätige dein Konto";

    private readonly ApiClient _api = new();
    private string _address = $"spec-{Guid.NewGuid():N}@example.test";
    private HttpResponseMessage? _response;
    private (string AccountId, string Token) _link;
    private (HttpStatusCode Status, string Body) _unconfirmedFeedback;

    private Task<HttpResponseMessage> RegisterAsync(string email, string password = Password) =>
        _api.PostAsync("/api/auth/register", new { email, password, language = "de", theme = "system" });

    private async Task CreateUnconfirmedAccountAsync()
    {
        (await RegisterAsync(_address)).EnsureSuccessStatusCode();
        var mail = (await Mailbox.WaitForAsync(_address, ConfirmationSubject)).First();
        var match = LinkPattern().Match(await Mailbox.TextAsync(mail.ID));
        _link = (Uri.UnescapeDataString(match.Groups["id"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
    }

    [GeneratedRegex(@"https://localhost:4200/confirm-email\?accountId=(?<id>[^&\s]+)&token=(?<token>\S+)")]
    private static partial Regex LinkPattern();

    [Given("zur Adresse existiert kein Konto")]
    public void GivenNoAccount() { } // jede Adresse enthält eine neue GUID

    [Given("zur Adresse existiert ein Konto")]
    public Task GivenAccount() => CreateUnconfirmedAccountAsync();

    [When("ein Besucher sich mit gültiger Adresse und gültigem Passwort registriert")]
    public async Task WhenRegisters() => _response = await RegisterAsync(_address);

    [When("ein Besucher sich mit einer Adresse beginnend mit {string} registriert")]
    public async Task WhenRegistersWithSpecialCharacters(string start)
    {
        _address = $"{start}-{Guid.NewGuid():N}@example.test";
        _response = await RegisterAsync(_address);
    }

    [When("ein Besucher sich erneut mit dieser Adresse registriert")]
    public async Task WhenRegistersAgain() => _response = await RegisterAsync(_address, "ein-anderes-langes-passwort");

    [When("ein Besucher sich mit einem Passwort unter 12 Zeichen registriert")]
    public async Task WhenShortPassword() => _response = await RegisterAsync(_address, "zu-kurz");

    [When("ein Besucher sich mit einer ungültigen Adresse registriert")]
    public async Task WhenInvalidAddress() => _response = await RegisterAsync("keine-adresse");

    [Then("wird die Registrierung angenommen")]
    public async Task ThenAccepted() =>
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Accepted);

    [Then("eine Nachricht {string} kommt an")]
    public async Task ThenMailArrives(string subject) =>
        await Assert.That((await Mailbox.WaitForAsync(_address, subject)).Count).IsEqualTo(1);

    [Then("wird die Registrierung wegen {string} abgelehnt")]
    public async Task ThenRejected(string code)
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var problem = await _response.Content.ReadFromJsonAsync<JsonElement>();
        var codes = problem.GetProperty("errors").GetProperty("errors").EnumerateArray().Select(e => e.GetString());
        await Assert.That(codes).Contains(code);
    }

    [Then("an die Adresse geht keine Nachricht")]
    public Task ThenNoMail() => AssertNoMailAsync(_address);

    // Erst wenn eine später ausgelöste Kontrollnachricht da ist, ist "keine Nachricht" aussagekräftig.
    private async Task AssertNoMailAsync(string address)
    {
        var control = $"control-{Guid.NewGuid():N}@example.test";
        (await RegisterAsync(control)).EnsureSuccessStatusCode();
        await Mailbox.WaitForAsync(control, ConfirmationSubject);
        await Task.Delay(TimeSpan.FromSeconds(3));
        await Assert.That(await Mailbox.ForAsync(address)).IsEmpty();
    }

    [Given("ein unbestätigtes Konto mit gültigem Bestätigungslink")]
    public Task GivenUnconfirmed() => CreateUnconfirmedAccountAsync();

    [Given("ein ungültiger Bestätigungslink")]
    public async Task GivenInvalidLink()
    {
        await CreateUnconfirmedAccountAsync();
        _link = (_link.AccountId, _link.Token[..^6] + "AAAAAA");
    }

    [When("der Inhaber den Link öffnet und sein Passwort eingibt")]
    [When("der Link geöffnet wird")]
    public Task WhenOpensLink() => ConfirmAsync(Password);

    private async Task ConfirmAsync(string password) => _response = await _api.PostAsync(
        "/api/auth/confirm-email", new { accountId = _link.AccountId, token = _link.Token, password });

    [Given("ein Konto, das eine fremde Person mit eigenem Passwort angelegt hat")]
    public Task GivenAccountCreatedByStranger() => CreateUnconfirmedAccountAsync();

    [When("der Inhaber der Adresse den Link mit einem anderen Passwort verwendet")]
    public Task WhenOwnerUsesOtherPassword() => ConfirmAsync("nur-der-inhaber-kennt-das");

    [Then("die fremde Person kann sich nicht anmelden")]
    public async Task ThenStrangerCannotSignIn()
    {
        var response = await _api.PostAsync("/api/auth/login", new { email = _address, password = Password });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await _api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("ist das Konto bestätigt")]
    public async Task ThenConfirmed()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        // Beobachtbar: Für ein bestätigtes Konto entsteht keine neue Bestätigungsnachricht.
        (await _api.PostAsync("/api/auth/resend-confirmation", new { email = _address })).EnsureSuccessStatusCode();
        await Task.Delay(TimeSpan.FromSeconds(3));
        await Assert.That((await Mailbox.ForAsync(_address)).Count).IsEqualTo(1);
    }

    [Then("bleibt das Konto unbestätigt")]
    public async Task ThenStillUnconfirmed()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        (await _api.PostAsync("/api/auth/resend-confirmation", new { email = _address })).EnsureSuccessStatusCode();
        await Mailbox.WaitForAsync(_address, ConfirmationSubject, count: 2);
    }

    [When("jemand für eine unbekannte Adresse eine neue Bestätigungsnachricht anfordert")]
    public async Task WhenResendUnknown() =>
        _response = await _api.PostAsync("/api/auth/resend-confirmation", new { email = _address });

    [Then("lautet die Rückmeldung wie bei einem unbestätigten Konto")]
    public async Task ThenSameFeedback()
    {
        var known = $"known-{Guid.NewGuid():N}@example.test";
        (await RegisterAsync(known)).EnsureSuccessStatusCode();
        var other = await _api.PostAsync("/api/auth/resend-confirmation", new { email = known });
        _unconfirmedFeedback = (other.StatusCode, await other.Content.ReadAsStringAsync());
        await Assert.That((_response!.StatusCode, await _response.Content.ReadAsStringAsync()))
            .IsEqualTo(_unconfirmedFeedback);
        await Mailbox.WaitForAsync(known, ConfirmationSubject, count: 2);
    }

    [Then("an die unbekannte Adresse geht keine Nachricht")]
    public Task ThenNoMailForUnknown() => AssertNoMailAsync(_address);

    public void Dispose() => _api.Dispose();
}
