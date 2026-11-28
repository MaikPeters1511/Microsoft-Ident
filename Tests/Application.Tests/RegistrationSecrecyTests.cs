using System.Text.Json;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Tests;

public class RegistrationSecrecyTests
{
    // Zweite Schutzschicht: Selbst wenn eine Registrierung gespeichert würde, fehlte das Passwort.
    [Test]
    public async Task SerializedRegistration_HasNoPassword()
    {
        EmailAddress.TryCreate("a@example.test", out var email);
        var registration = new CompleteRegistration(email, "streng-geheim-7f3a", Language.German, Theme.System,
            ColorTheme.Aurora);

        var json = JsonSerializer.Serialize(registration, JsonSerializerOptions.Web);

        await Assert.That(json).DoesNotContain("streng-geheim-7f3a").And.DoesNotContain("password", StringComparison.OrdinalIgnoreCase);
        await Assert.That(registration.Password).IsEqualTo("streng-geheim-7f3a");
    }
}
