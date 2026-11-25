using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

public class AccountFlowTests
{
    [Test]
    public async Task RegisterConfirmSignIn_AndReturnToTheRequestedPage()
    {
        await using var session = await Browsers.NewSessionAsync();
        var page = session.Page;
        var address = AccountFixture.NewAddress();

        await page.GotoAsync("/register");
        await page.Field("E-Mail-Adresse").FillAsync(address);
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Registrieren").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Fast geschafft" })).ToBeVisibleAsync();

        var (accountId, token) = await AccountFixture.LinkAsync(address, AccountFixture.ConfirmationSubject, "confirm-email");
        await page.GotoAsync($"/confirm-email?accountId={Uri.EscapeDataString(accountId)}&token={Uri.EscapeDataString(token)}");
        // Das Token darf nicht in Adresszeile und Verlauf bleiben.
        await Expect(page).ToHaveURLAsync(new Regex("/confirm-email$"));
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Konto bestätigen").ClickAsync();
        await Expect(page.GetByText("Dein Konto ist bestätigt.")).ToBeVisibleAsync();

        await page.GotoAsync("/profile");
        await page.ExpectPathAsync("/login");
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
        await Expect(page.GetByText(address)).ToBeVisibleAsync();

        await page.SignOutAsync();
        await page.GotoAsync("/profile");
        await page.ExpectPathAsync("/login");
    }
}
