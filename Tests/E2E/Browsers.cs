using System.Text.Json;
using App.Specs.Support;
using Microsoft.Playwright;

namespace App.E2E;

/// <summary>Eigener Kontext je Test: eigene Cookies und Einstellungen, nie das Profil der Person am Rechner.</summary>
public sealed class UiSession(IBrowserContext context, IPage page) : IAsyncDisposable
{
    private ICDPSession? _devtools;
    private string? _authenticatorId;

    public IPage Page => page;
    public IBrowserContext Context => context;

    /// <summary>Virtueller Authenticator mit Benutzerverifikation (nur Chromium).</summary>
    public async Task AddAuthenticatorAsync()
    {
        _devtools = await context.NewCDPSessionAsync(page);
        await _devtools.SendAsync("WebAuthn.enable");
        var result = await _devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true,
                ["hasUserVerification"] = true, ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
        _authenticatorId = result!.Value.GetProperty("authenticatorId").GetString();
    }

    /// <summary>Ohne Conditional UI meldet sich nur an, wer den Button betätigt.</summary>
    public Task DisableConditionalUiAsync() => context.AddInitScriptAsync(
        "if (window.PublicKeyCredential) PublicKeyCredential.isConditionalMediationAvailable = async () => false;");

    public async ValueTask DisposeAsync() => await context.CloseAsync();
}

public static class Browsers
{
    private static readonly Lazy<Task<(IPlaywright Playwright, IBrowser Browser)>> Instance = new(LaunchAsync);

    private static async Task<(IPlaywright, IBrowser)> LaunchAsync()
    {
        var playwright = await Playwright.CreateAsync();
        // Standard ist das installierte Chrome; so muss kein Browser heruntergeladen werden.
        var browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = Environment.GetEnvironmentVariable("E2E_BROWSER_CHANNEL") ?? "chrome",
        });
        return (playwright, browser);
    }

    public static async Task<UiSession> NewSessionAsync(
        ColorScheme scheme = ColorScheme.Light, int width = 1280, string? storageState = null)
    {
        await AppUnderTest.GetAsync();
        var context = await (await Instance.Value).Browser.NewContextAsync(new()
        {
            BaseURL = "https://localhost:4200", Locale = "de-DE", ColorScheme = scheme,
            ViewportSize = new() { Width = width, Height = 800 }, StorageState = storageState,
        });
        return new(context, await context.NewPageAsync());
    }

    public static async Task CloseAsync()
    {
        if (!Instance.IsValueCreated || !Instance.Value.IsCompletedSuccessfully) return;
        var (playwright, browser) = await Instance.Value;
        await browser.CloseAsync();
        playwright.Dispose();
    }
}
