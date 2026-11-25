using static Microsoft.Playwright.Assertions;
using App.Specs.Support;

namespace App.E2E;

public class TwoFactorFlowTests
{
    [Test]
    public async Task EnableTwoFactor_ThenSignInWithAppCodeAndRecoveryCode()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        await page.SignInAsync(address);
        var (key, recovery) = await page.EnableTwoFactorAsync();
        await Expect(page.GetByText("2FA ist aktiv.")).ToBeVisibleAsync();
        await page.SignOutAsync();

        await page.FillSignInAsync(address);
        // Der Code aus der Einrichtung gilt nicht noch einmal; der nächste Zeitschritt wird akzeptiert.
        await page.Field("App-Code").FillAsync(Totp.Code(key, 1));
        await page.Button("Bestätigen").ClickAsync();
        await page.ExpectPathAsync("/profile");
        await page.SignOutAsync();

        await page.FillSignInAsync(address);
        await page.Button("Wiederherstellungscode verwenden").ClickAsync();
        await page.Field("Wiederherstellungscode").FillAsync(recovery);
        await page.Button("Bestätigen").ClickAsync();
        await page.ExpectPathAsync("/profile");
    }
}
