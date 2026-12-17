using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class AccountDeletionSteps : IDisposable
{
    private const string Deletion = "/api/account/deletion";
    private const string Cancel = "/api/account/deletion/cancel";
    private const string NewPassword = "ein-neues-langes-passwort";

    private readonly ApiClient _first = new();
    private readonly ApiClient _second = new();
    private readonly ApiClient _anonymous = new();
    private readonly ApiClient _old = new(); // eine Sitzung, die schon vor dem Antrag bestand
    private readonly string _address = AccountFixture.NewAddress();
    private Actor? _actor;
    private string _id = "";
    private string _key = "";
    private long _used;
    private (string AccountId, string Token) _link;
    private HttpResponseMessage? _response;
    private HttpResponseMessage? _passwordSignIn;
    private HttpResponseMessage? _passkeySignIn;
    private List<(string? ActorId, string Action)> _audit = [];
    private string _otherId = "";

    // --- Datenbank: nur lesen und die Fälligkeit setzen; die Anwendung bietet dafür bewusst nichts an. ---

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var app = await AppUnderTest.GetAsync();
        var connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)Convert.ChangeType(result, typeof(T));
    }

    private static async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private Task<string?> IdAsync() => ScalarAsync<string>(
        """SELECT "Id" FROM "AspNetUsers" WHERE "NormalizedEmail" = upper(@e)""", ("e", _address));

    private Task<bool> ExistsAsync() => ScalarAsync<bool>(
        """SELECT EXISTS (SELECT 1 FROM "AspNetUsers" WHERE "Id" = @id)""", ("id", _id));

    private Task<bool> PendingAsync() => ScalarAsync<bool>(
        """SELECT EXISTS (SELECT 1 FROM "AspNetUsers" WHERE "Id" = @id AND "DeletionDueAt" IS NOT NULL)""", ("id", _id));

    private Task MakeDueAsync(string interval) => ExecuteAsync(
        $"""UPDATE "AspNetUsers" SET "DeletionDueAt" = now() - interval '{interval}' WHERE "Id" = @id""", ("id", _id));

    /// <summary>Der Dienst läuft im Testlauf jede Sekunde. Wartet, bis das Konto verschwunden ist.</summary>
    private async Task WaitUntilGoneAsync()
    {
        var watch = Stopwatch.StartNew();
        while (await ExistsAsync() && watch.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(500);
        await Assert.That(await ExistsAsync()).IsFalse();
    }

    // --- Konten ---

    private async Task SignInAsync(ApiClient client, string? password = null) =>
        (await client.PostAsync("/api/auth/login", new { email = _address, password = password ?? AccountFixture.Password }))
            .EnsureSuccessStatusCode();

    private async Task CreatePlainAccountAsync()
    {
        await AccountFixture.CreateConfirmedAsync(_first, _address);
        await SignInAsync(_first);
        _id = (await IdAsync())!;
    }

    private async Task CreateActorAsync()
    {
        _actor = new Actor(_address);
        await _actor.SetUpAsync();
        _id = (await IdAsync())!;
    }

    private async Task RequestDeletionAsync(ApiClient client)
    {
        var response = await client.PostAsync(Deletion, new { });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        _link = await AccountFixture.LinkAsync(_address, "Dein Konto wird gelöscht", "cancel-deletion");
    }

    private static async Task<string> CodeOfAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.TryGetProperty("code", out var code) ? code.GetString()! : "";
    }

    private Task<HttpResponseMessage> CancelAsync(string password, string? token = null) =>
        _anonymous.PostAsync(Cancel, new { accountId = _link.AccountId, token = token ?? _link.Token, password });

    // --- Antrag ---

    [Given("ein Konto mit zwei angemeldeten Geräten")]
    public async Task GivenTwoDevices()
    {
        await CreatePlainAccountAsync();
        await SignInAsync(_second);
    }

    [When("der Inhaber auf dem ersten Gerät die Löschung beantragt")]
    public async Task WhenRequestsOnFirst() => _response = await _first.PostAsync(Deletion, new { });

    [Then("ist das erste Gerät abgemeldet")]
    public async Task ThenFirstSignedOut()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That((await _first.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("auch das zweite Gerät ist innerhalb von 1 Minute abgemeldet")]
    public async Task ThenSecondSignedOut()
    {
        var watch = Stopwatch.StartNew();
        while ((await _second.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized
            && watch.Elapsed < TimeSpan.FromSeconds(60))
            await Task.Delay(500);
        await Assert.That((await _second.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("die Löschung ist für den Tag in 14 Tagen vorgemerkt")]
    public async Task ThenDueInFourteenDays()
    {
        var period = await ScalarAsync<double>(
            """SELECT extract(epoch FROM ("DeletionDueAt" - "DeletionRequestedAt"))::double precision FROM "AspNetUsers" WHERE "Id" = @id""",
            ("id", _id));
        var age = await ScalarAsync<double>(
            """SELECT extract(epoch FROM (now() - "DeletionRequestedAt"))::double precision FROM "AspNetUsers" WHERE "Id" = @id""",
            ("id", _id));
        await Assert.That(period).IsEqualTo(TimeSpan.FromDays(14).TotalSeconds);
        await Assert.That(age).IsBetween(0, 120);
    }

    [Then("der Inhaber erhält eine Nachricht mit dem Zeitpunkt und dem Weg zum Widerruf")]
    public async Task ThenMailNamesDateAndLink()
    {
        var mail = (await Mailbox.WaitForAsync(_address, "Dein Konto wird gelöscht")).First();
        var text = await Mailbox.TextAsync(mail.ID);
        var date = await ScalarAsync<string>(
            """SELECT to_char("DeletionDueAt" AT TIME ZONE 'UTC', 'YYYY-MM-DD') FROM "AspNetUsers" WHERE "Id" = @id""",
            ("id", _id));
        await Assert.That(text).Contains(date!);
        await Assert.That(text).Contains("/cancel-deletion?accountId=");
    }

    [Given("ein Konto mit Passkey, das nur mit Passwort angemeldet ist")]
    public async Task GivenPasskeyAccountWithPasswordSession()
    {
        await CreateActorAsync();
        (await _actor!.Api.PostAsync("/api/auth/logout", new { })).EnsureSuccessStatusCode();
        await _actor.SignInWithPasswordAsync();
    }

    [When("der Inhaber die Löschung beantragt")]
    public async Task WhenOwnerRequests() => _response = await (_actor?.Api ?? _first).PostAsync(Deletion, new { });

    [Then("wird der Antrag abgelehnt")]
    public async Task ThenRequestRefused()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(await CodeOfAsync(_response)).IsEqualTo("auth.strong_sign_in_required");
    }

    [Then("es ist keine Löschung vorgemerkt")]
    public async Task ThenNothingPending() => await Assert.That(await PendingAsync()).IsFalse();

    [When("jemand ohne Sitzung die Löschung beantragt")]
    public async Task WhenAnonymousRequests() => _response = await _anonymous.PostAsync(Deletion, new { });

    [Then("wird die Anfrage als nicht angemeldet abgelehnt")]
    public async Task ThenUnauthorized() =>
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

    // --- Anmelden in der Löschfrist ---

    [Given("ein Konto mit Passkey, dessen Löschung beantragt ist")]
    public async Task GivenPasskeyAccountPending()
    {
        await CreateActorAsync();
        await RequestDeletionAsync(_actor!.Api);
    }

    [Given("ein Konto, dessen Löschung beantragt ist")]
    public async Task GivenPending()
    {
        await CreatePlainAccountAsync();
        await SignInAsync(_old);
        await RequestDeletionAsync(_first);
    }

    [When("jemand sich mit dem richtigen Passwort anmeldet")]
    public async Task WhenPasswordSignIn() => _passwordSignIn = await _second.PostAsync("/api/auth/login",
        new { email = _address, password = AccountFixture.Password });

    [When("jemand sich mit dem Passkey anmeldet")]
    public async Task WhenPasskeySignIn() => _passkeySignIn = await _actor!.TryPasskeySignInAsync();

    [Then("wird die Anmeldung mit Passwort abgelehnt")]
    public async Task ThenPasswordRefused() =>
        await Assert.That(_passwordSignIn!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

    [Then("die Ablehnung gleicht der bei einem falschen Passwort")]
    public async Task ThenLooksLikeWrongPassword()
    {
        using var other = new ApiClient();
        var wrong = await other.PostAsync("/api/auth/login", new { email = _address, password = "falsches-passwort-123" });
        await Assert.That(_passwordSignIn!.StatusCode).IsEqualTo(wrong.StatusCode);
        await Assert.That(await CodeOfAsync(_passwordSignIn)).IsEqualTo(await CodeOfAsync(wrong));
    }

    [Then("die Anmeldung mit Passkey wird abgelehnt")]
    public async Task ThenPasskeyRefused()
    {
        await Assert.That(_passkeySignIn!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await _actor!.Api.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [When("der Inhaber sein Passwort zurücksetzt und sich mit dem neuen anmelden will")]
    public async Task WhenResetsPassword()
    {
        (await _second.PostAsync("/api/auth/forgot-password", new { email = _address })).EnsureSuccessStatusCode();
        var reset = await AccountFixture.LinkAsync(_address, "Passwort zurücksetzen", "reset-password");
        (await _second.PostAsync("/api/auth/reset-password",
            new { accountId = reset.AccountId, token = reset.Token, password = NewPassword })).EnsureSuccessStatusCode();
        _passwordSignIn = await _second.PostAsync("/api/auth/login", new { email = _address, password = NewPassword });
    }

    [Then("wird die Anmeldung abgelehnt")]
    public async Task ThenSignInRefused() =>
        await Assert.That(_passwordSignIn!.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

    [When("ein Administrator das Konto sperrt und wieder entsperrt")]
    public async Task WhenAdministratorBlocksAndUnblocks() =>
        await AdminFixture.AsInitialAsync(async admin =>
        {
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/block", new { })).EnsureSuccessStatusCode();
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/unblock", new { })).EnsureSuccessStatusCode();
            return true;
        });

    [Then("bleibt die Löschung vorgemerkt")]
    public async Task ThenStillPending() => await Assert.That(await PendingAsync()).IsTrue();

    [Then("das Konto lässt sich nicht anmelden")]
    public async Task ThenCannotSignIn()
    {
        var response = await _second.PostAsync("/api/auth/login", new { email = _address, password = AccountFixture.Password });
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    // --- Widerruf ---

    [When("der Inhaber den Widerrufslink öffnet und sein Passwort eingibt")]
    public async Task WhenCancels() => _response = await CancelAsync(AccountFixture.Password);

    [Then("ist die Löschung aufgehoben")]
    public async Task ThenCancelled()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(await PendingAsync()).IsFalse();
    }

    [Then("der Inhaber kann sich wieder anmelden")]
    public async Task ThenCanSignIn() => await SignInAsync(_second);

    // Der Widerruf macht das Konto wieder nutzbar, aber nicht die Sitzungen von vor dem Antrag: Der Antrag hat den
    // Security Stamp geändert, der Widerruf ändert ihn nicht zurück.
    [Then("frühere Sitzungen bleiben beendet")]
    public async Task ThenOldSessionsStayEnded()
    {
        var watch = Stopwatch.StartNew();
        while ((await _old.GetAsync("/api/auth/me")).StatusCode != HttpStatusCode.Unauthorized
            && watch.Elapsed < TimeSpan.FromSeconds(20))
            await Task.Delay(500);
        await Assert.That((await _old.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Then("der Inhaber erhält eine Nachricht über den Widerruf")]
    public async Task ThenCancelMail() =>
        await Mailbox.WaitForAsync(_address, "Löschung deines Kontos widerrufen");

    [When("jemand den Link mit einem falschen Passwort verwendet")]
    public async Task WhenWrongPassword() => _response = await CancelAsync("falsches-passwort-123");

    [Then("der Fehlversuch zählt zur automatischen Sperre")]
    public async Task ThenCountsAsFailure()
    {
        await Assert.That(await ScalarAsync<int>("""SELECT "AccessFailedCount" FROM "AspNetUsers" WHERE "Id" = @id""",
            ("id", _id))).IsEqualTo(1);
    }

    [When("der Inhaber den Link erneut verwendet")]
    public async Task WhenCancelsAgain() => _response = await CancelAsync(AccountFixture.Password);

    [Then("wird der erneut verwendete Link abgelehnt")]
    public Task ThenReuseRefused() => AssertInvalidLinkAsync();

    [Given("das Konto ist inzwischen gelöscht")]
    public async Task GivenDeletedMeanwhile()
    {
        await MakeDueAsync("1 minute");
        await WaitUntilGoneAsync();
    }

    [When("der Widerrufslink verwendet wird")]
    public async Task WhenLinkUsed() => _response = await CancelAsync(AccountFixture.Password);

    [When("ein veränderter Link verwendet wird")]
    public async Task WhenAlteredLink() =>
        _response = await CancelAsync(AccountFixture.Password, (_link.Token[0] == 'A' ? "B" : "A") + _link.Token[1..]);

    [Then("wird der Link abgelehnt wie ein ungültiger")]
    public Task ThenInvalidLink() => AssertInvalidLinkAsync();

    [Then("die Löschung bleibt vorgemerkt")]
    public async Task ThenPendingStays() => await Assert.That(await PendingAsync()).IsTrue();

    private async Task AssertInvalidLinkAsync()
    {
        await Assert.That(_response!.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await _response.Content.ReadAsStringAsync()).Contains("token.invalid");
    }

    // --- Löschen ---

    [Given("ein Konto mit Passkey und zweitem Faktor, dessen Löschzeitpunkt erreicht ist")]
    public async Task GivenPasskeyAndSecondFactorDue()
    {
        await CreateActorAsync();
        var setup = await (await _actor!.Api.PostAsync("/api/auth/two-factor/setup", new { }))
            .Content.ReadFromJsonAsync<JsonElement>();
        _key = setup.GetProperty("sharedKey").GetString()!;
        _used = Totp.Window();
        (await _actor.Api.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(_key, _used) }))
            .EnsureSuccessStatusCode();
        await RequestDeletionAsync(_actor.Api);
        await MakeDueAsync("1 minute");
    }

    [Given("ein Konto, dessen Löschzeitpunkt erreicht ist")]
    public async Task GivenDue()
    {
        await GivenPending();
        await MakeDueAsync("1 minute");
    }

    [Given("ein Konto, dessen Löschzeitpunkt schon länger überschritten ist")]
    public async Task GivenLongOverdue()
    {
        await GivenPending();
        await MakeDueAsync("5 hours");
    }

    [Given("ein Konto mit Einträgen im Admin-Protokoll, dessen Löschzeitpunkt erreicht ist")]
    public async Task GivenAuditedDue()
    {
        await CreatePlainAccountAsync();
        await AdminFixture.AsInitialAsync(async admin =>
        {
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/block", new { })).EnsureSuccessStatusCode();
            (await admin.Api.PostAsync($"/api/admin/users/{_id}/unblock", new { })).EnsureSuccessStatusCode();
            return true;
        });
        await SignInAsync(_second); // die Sperre hat die Sitzung beendet
        await RequestDeletionAsync(_second);
        _audit = await AdminFixture.AuditAsync(_id);
        await MakeDueAsync("1 minute");
    }

    [When("der Dienst die fälligen Löschungen verarbeitet")]
    public Task WhenServiceRuns() => WaitUntilGoneAsync();

    [Then("existiert das Konto samt Passkeys und Rollen nicht mehr")]
    public async Task ThenAccountAndFactorsGone()
    {
        await Assert.That(await ExistsAsync()).IsFalse();
        foreach (var table in new[] { "AspNetUserPasskeys", "AspNetUserRoles", "AspNetUserTokens", "AspNetUserLogins", "AspNetUserClaims" })
            await Assert.That(await ScalarAsync<long>($"""SELECT count(*) FROM "{table}" WHERE "UserId" = @id""", ("id", _id)))
                .IsEqualTo(0L);
        await Assert.That(await ScalarAsync<long>("""SELECT count(*) FROM "UsedAuthenticatorCodes" WHERE "AccountId" = @id""",
            ("id", _id))).IsEqualTo(0L);
    }

    [Then("existiert das Konto nicht mehr")]
    public async Task ThenGone() => await Assert.That(await ExistsAsync()).IsFalse();

    [Then("erhält die bisherige Adresse eine Nachricht, dass das Konto gelöscht wurde")]
    public async Task ThenFinalMail() => await Mailbox.WaitForAsync(_address, "Dein Konto wurde gelöscht");

    [Then("die Nachricht enthält keinen Link und keine Kontodaten")]
    public async Task ThenFinalMailIsPlain()
    {
        var mail = (await Mailbox.WaitForAsync(_address, "Dein Konto wurde gelöscht")).First();
        var text = await Mailbox.TextAsync(mail.ID);
        await Assert.That(text).DoesNotContain("http");
        await Assert.That(text).DoesNotContain(_address);
        await Assert.That(text).DoesNotContain(_id);
    }

    [Then("bleiben die Einträge im Admin-Protokoll unverändert erhalten")]
    public async Task ThenAuditKept()
    {
        await Assert.That(_audit.Select(a => a.Action)).IsEquivalentTo(new[] { "Block", "Unblock" });
        await Assert.That(await AdminFixture.AuditAsync(_id)).IsEquivalentTo(_audit);
    }

    [When("sich jemand mit derselben Adresse registriert")]
    public async Task WhenRegistersAgain()
    {
        // Die Bestätigungsnachricht des alten Kontos liegt noch im Postfach: auf die zweite warten.
        (await _anonymous.PostAsync("/api/auth/register",
            new { email = _address, password = AccountFixture.Password, language = "de", theme = "system" }))
            .EnsureSuccessStatusCode();
        await Mailbox.WaitForAsync(_address, AccountFixture.ConfirmationSubject, 2);
        var (accountId, token) = await AccountFixture.LinkAsync(_address, AccountFixture.ConfirmationSubject, "confirm-email");
        (await _anonymous.PostAsync("/api/auth/confirm-email", new { accountId, token, password = AccountFixture.Password }))
            .EnsureSuccessStatusCode();
        _otherId = (await IdAsync())!;
    }

    [Then("entsteht ein neues Konto ohne Verbindung zum alten")]
    public async Task ThenNewAccount()
    {
        await Assert.That(_otherId).IsNotEqualTo(_id);
        await Assert.That(await ScalarAsync<bool>(
            """SELECT "DeletionDueAt" IS NULL AND NOT EXISTS (SELECT 1 FROM "AspNetUserPasskeys" WHERE "UserId" = @id) FROM "AspNetUsers" WHERE "Id" = @id""",
            ("id", _otherId))).IsTrue();
        await SignInAsync(_second);
    }

    [When("der Dienst mehrmals gelaufen ist")]
    public Task WhenServiceRanSeveralTimes() => Task.Delay(TimeSpan.FromSeconds(6)); // Der Dienst läuft jede Sekunde.

    [Then("bleibt das Konto unverändert")]
    public async Task ThenUntouched()
    {
        await Assert.That(await ExistsAsync()).IsTrue();
        await Assert.That(await PendingAsync()).IsTrue();
    }

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
        _anonymous.Dispose();
        _old.Dispose();
        _actor?.Dispose();
    }
}
