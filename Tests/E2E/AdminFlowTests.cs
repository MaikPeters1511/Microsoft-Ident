using App.Specs.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace App.E2E;

/// <summary>Meldet den ersten Administrator einmal stark an; Tests übernehmen seine Cookies.</summary>
public static class StrongAdmin
{
    private static readonly Lazy<Task<string>> State = new(CreateAsync);

    public static Task EnsureAsync() => State.Value;

    public static async Task<UiSession> NewSessionAsync(ColorScheme scheme = ColorScheme.Light, int width = 1280) =>
        await Browsers.NewSessionAsync(scheme, width, await State.Value);

    private static async Task<string> CreateAsync()
    {
        using var api = new ApiClient();
        await AccountFixture.CreateConfirmedAsync(api, AppUnderTest.InitialAdmin);
        await using var session = await Browsers.NewSessionAsync();
        await session.DisableConditionalUiAsync();
        await session.AddAuthenticatorAsync();
        var page = session.Page;
        await page.SignInAsync(AppUnderTest.InitialAdmin);
        await page.Button("Passkey hinzufügen").ClickAsync();
        await Expect(page.GetByText("Passkey 1")).ToBeVisibleAsync();
        await page.SignOutAsync();

        // Der erste Administrator entsteht beim Start.
        await ExclusiveAppHost.RestartApiAsync(await AppUnderTest.GetAsync());
        await SignInUntilAdministratorAsync(page);

        // Nur mit Passwort angemeldet reicht die Rolle nicht.
        await page.SignOutAsync();
        await page.SignInAsync(AppUnderTest.InitialAdmin);
        await page.GetByRole(AriaRole.Link, new() { Name = "Administration" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("starke Anmeldung");
        await page.SignOutAsync();
        await page.Button("Mit Passkey anmelden").ClickAsync();
        await page.ExpectPathAsync("/profile");
        return await session.Context.StorageStateAsync();
    }

    // Nach dem Neustart kann die API noch kurz fehlen. Maßgeblich ist, dass die Rolle sichtbar wird.
    private static async Task SignInUntilAdministratorAsync(IPage page)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            try
            {
                await page.GotoAsync("/login");
                await page.Button("Mit Passkey anmelden").ClickAsync(new() { Timeout = 3000 });
                await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Administration" }))
                    .ToBeVisibleAsync(new() { Timeout = 3000 });
                return;
            }
            catch (Exception exception) when (exception is PlaywrightException && DateTime.UtcNow < deadline)
            {
                await Task.Delay(1000);
            }
        }
    }
}

public class AdminFlowTests
{
    [Test]
    public async Task SearchBlockAndUnblockAnAccount()
    {
        var address = await Ui.NewConfirmedAccountAsync();
        await using var admin = await StrongAdmin.NewSessionAsync();
        await using var visitor = await Browsers.NewSessionAsync();
        var page = admin.Page;

        await page.GotoAsync("/admin/users");
        await page.Field("Suche nach E-Mail oder Anzeigename").FillAsync(address);
        await page.Button("Suchen").ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = address }).ClickAsync();
        await page.Button("Konto sperren").ClickAsync();
        await page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Konto sperren" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status)).ToContainTextAsync("Die Aktion wurde ausgeführt.");

        await visitor.Page.GotoAsync("/login");
        await visitor.Page.FillSignInAsync(address);
        await Expect(visitor.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("E-Mail oder Passwort ist falsch");

        await page.Button("Konto entsperren").ClickAsync();
        await Expect(page.Button("Konto sperren")).ToBeVisibleAsync();
        await visitor.Page.FillSignInAsync(address);
        await visitor.Page.ExpectPathAsync("/profile");
    }
}
