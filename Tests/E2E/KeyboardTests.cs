using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class KeyboardTests
{
    private static async Task TabToAsync(IPage page, ILocator target)
    {
        for (var i = 0; i < 40; i++)
        {
            if (await target.EvaluateAsync<bool>("element => element === document.activeElement")) return;
            await page.Keyboard.PressAsync("Tab");
        }
        throw new InvalidOperationException($"Nicht per Tastatur erreichbar: {target}");
    }

    private static async Task EnterAsync(IPage page, ILocator field, string text)
    {
        await TabToAsync(page, field);
        await page.Keyboard.TypeAsync(text);
    }

    private static async Task ActivateAsync(IPage page, ILocator control)
    {
        await TabToAsync(page, control);
        await page.Keyboard.PressAsync("Enter");
    }

    [Test]
    public async Task RegisterAndSignIn_ByKeyboardOnly()
    {
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        var address = AccountFixture.NewAddress();

        await page.GotoAsync("/register");
        // Fehlerfall: Fokus auf dem Feld, die Meldung ist seine Beschreibung.
        await ActivateAsync(page, page.Button("Registrieren"));
        await Expect(page.Field("E-Mail-Adresse")).ToBeFocusedAsync();
        await Expect(page.Field("E-Mail-Adresse")).ToHaveAccessibleDescriptionAsync("Gib eine gültige E-Mail-Adresse ein.");

        await page.Keyboard.TypeAsync(address);
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Fast geschafft" })).ToBeFocusedAsync();

        var (accountId, token) = await AccountFixture.LinkAsync(address, AccountFixture.ConfirmationSubject, "confirm-email");
        await page.GotoAsync($"/confirm-email?accountId={Uri.EscapeDataString(accountId)}&token={Uri.EscapeDataString(token)}");
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByText("Dein Konto ist bestätigt.")).ToBeVisibleAsync();

        // 2FA vorbereiten; geprüft wird hier die Anmeldung.
        await page.SignInAsync(address);
        var (key, _) = await page.EnableTwoFactorAsync();
        await ActivateAsync(page, page.Button("Abmelden"));
        await page.ExpectPathAsync("/login");

        await EnterAsync(page, page.Field("E-Mail-Adresse"), address);
        await EnterAsync(page, page.Field("Passwort"), AccountFixture.Password);
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Field("App-Code")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Field("App-Code")).ToHaveAccessibleDescriptionAsync("Gib einen Code ein.");
        await page.Keyboard.TypeAsync(Totp.Code(key, 1));
        await page.Keyboard.PressAsync("Enter");

        await page.ExpectPathAsync("/profile");
    }
}
