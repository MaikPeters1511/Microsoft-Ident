using System.Text.RegularExpressions;
using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

/// <summary>Bedienung über sichtbare Namen, so wie Menschen und Hilfstechnik die Seite wahrnehmen.</summary>
public static partial class Ui
{
    public static ILocator Button(this IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    public static ILocator Field(this IPage page, string label) => page.GetByLabel(label, new() { Exact = true });

    public static async Task FillSignInAsync(this IPage page, string address)
    {
        await page.Field("E-Mail-Adresse").FillAsync(address);
        await page.Field("Passwort").FillAsync(AccountFixture.Password);
        await page.Button("Anmelden").ClickAsync();
    }

    public static async Task SignInAsync(this IPage page, string address)
    {
        await page.GotoAsync("/login");
        await page.FillSignInAsync(address);
        await page.ExpectPathAsync("/profile");
    }

    public static async Task SignOutAsync(this IPage page)
    {
        await page.Button("Abmelden").ClickAsync();
        await page.ExpectPathAsync("/login");
    }

    public static Task ExpectPathAsync(this IPage page, string path) =>
        Expect(page).ToHaveURLAsync(new Regex($"{Regex.Escape(path)}(\\?.*)?$"));

    public static async Task<string> NewConfirmedAccountAsync()
    {
        using var api = new ApiClient();
        var address = AccountFixture.NewAddress();
        await AccountFixture.CreateConfirmedAsync(api, address);
        return address;
    }

    public static ILocator TwoFactorSection(this IPage page) =>
        page.Locator("section[aria-labelledby=two-factor-heading]");

    /// <summary>Richtet 2FA über die Oberfläche ein; liefert Schlüssel und einen Wiederherstellungscode.</summary>
    public static async Task<(string Key, string RecoveryCode)> EnableTwoFactorAsync(this IPage page)
    {
        await page.Button("2FA einrichten").ClickAsync();
        var key = (await page.TwoFactorSection().Locator("p code").InnerTextAsync()).Trim();
        await page.Field("App-Code").FillAsync(Totp.Code(key));
        await page.Button("Aktivieren").ClickAsync();
        var first = page.TwoFactorSection().Locator("li code").First;
        var recovery = (await first.InnerTextAsync()).Trim();
        await page.Button("Ich habe die Codes gespeichert").ClickAsync();
        return (key, recovery);
    }
}
