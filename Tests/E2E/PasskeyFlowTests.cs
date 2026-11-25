namespace App.E2E;

public class PasskeyFlowTests
{
    [Test]
    public async Task ConditionalUi_SignsInWithoutTypingAnAddress()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;
        await page.SignInAsync(address);
        await page.Button("Passkey hinzufügen").ClickAsync();
        await Microsoft.Playwright.Assertions.Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();

        // Nach dem Abmelden startet die Anmeldeseite die Conditional UI von selbst. Auf die Adresse zu warten
        // genügt nicht: Direkt nach dem Klick steht dort noch /profile. Maßgeblich ist die Passkey-Anmeldung.
        await page.RunAndWaitForResponseAsync(
            () => page.Button("Abmelden").ClickAsync(),
            response => response.Url.EndsWith("/api/auth/passkeys/sign-in", StringComparison.Ordinal)
                && response.Status == 204,
            new() { Timeout = 15_000 });

        await page.ExpectPathAsync("/profile");
    }
}
