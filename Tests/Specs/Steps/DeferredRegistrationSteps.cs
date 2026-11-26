using System.Net;
using App.Specs.Support;
using Aspire.Hosting.Testing;
using Npgsql;
using Reqnroll;

namespace App.Specs.Steps;

[Binding]
public sealed class DeferredRegistrationSteps
{
    private readonly string _address = AccountFixture.NewAddress();
    private NpgsqlConnection? _connection;
    private NpgsqlTransaction? _block;
    private HttpStatusCode? _status;

    [Given("Konten können gerade nicht gespeichert werden")]
    public async Task GivenWritesBlocked()
    {
        var app = await AppUnderTest.GetAsync();
        _connection = new NpgsqlConnection(await app.GetConnectionStringAsync("appdb"));
        await _connection.OpenAsync();
        _block = await _connection.BeginTransactionAsync();
        // Lesen bleibt möglich, Schreiben wartet. Gilt auch für parallele Scenarios, deshalb nur kurz halten.
        await using var command = new NpgsqlCommand("""LOCK TABLE "AspNetUsers" IN EXCLUSIVE MODE""", _connection, _block);
        await command.ExecuteNonQueryAsync();
    }

    [When("ein Besucher sich währenddessen mit gültiger Adresse und gültigem Passwort registriert")]
    public async Task WhenRegistersWhileBlocked()
    {
        using var api = new ApiClient();
        var registration = api.PostAsync("/api/auth/register",
            new { email = _address, password = AccountFixture.Password, language = "de", theme = "system" });
        if (await Task.WhenAny(registration, Task.Delay(TimeSpan.FromSeconds(5))) == registration)
            _status = (await registration).StatusCode;
        else
        {
            await ReleaseAsync(); // sonst hinge die Anfrage und mit ihr die anderen Scenarios
            await registration;
        }
    }

    [Then("wird die Registrierung angenommen, ohne auf das Speichern zu warten")]
    public async Task ThenAcceptedAtOnce()
    {
        await Assert.That(_status).IsEqualTo(HttpStatusCode.Accepted);
        await Assert.That(await Mailbox.ForAsync(_address)).IsEmpty();
    }

    [Then("die Bestätigungsnachricht kommt an, sobald wieder gespeichert werden kann")]
    public async Task ThenMailAfterRelease()
    {
        await ReleaseAsync();
        await Mailbox.WaitForAsync(_address, AccountFixture.ConfirmationSubject);
    }

    [AfterScenario]
    public async Task ReleaseAsync()
    {
        if (_block is not null) await _block.RollbackAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        (_block, _connection) = (null, null);
    }
}
