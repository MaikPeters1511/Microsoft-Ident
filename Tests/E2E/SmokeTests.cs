using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class SmokeTests
{
    [Test]
    public async Task VirtualAuthenticator_CreatesAndUsesAPasskey()
    {
        using var api = new ApiClient();
        var address = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(api, address);
        await using var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;

        await page.GotoAsync("/login");
        await page.GetByLabel("E-Mail-Adresse").FillAsync(address);
        await page.GetByLabel("Passwort", new() { Exact = true }).FillAsync(AccountFixture.Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Anmelden", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Passkey hinzufügen" }).ClickAsync();
        await Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Abmelden", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Mit Passkey anmelden" }).ClickAsync();

        await Expect(page).ToHaveURLAsync(new Regex("/profile$"));
    }
}
