using App.Application.Abstractions;

namespace App.Application.Tests;

internal sealed class FakeSecondFactor(FakeAccounts accounts) : ISecondFactorService
{
    public const string Code = "123456";
    private readonly List<string> _recovery = ["code-1", "code-2"];

    public int CodeChecks;
    public Action? OnChanged { get; set; }
    public Action? OnVerify { get; set; }

    public Task<TwoFactorStatus> StatusAsync(string accountId) =>
        Task.FromResult(new TwoFactorStatus(accounts.HasTwoFactor(accountId), _recovery.Count));

    public Task<AuthenticatorSetup> BeginSetupAsync(string accountId) =>
        Task.FromResult(new AuthenticatorSetup("KEY", "otpauth://totp/App:x?secret=KEY"));

    public async Task<bool> VerifyAuthenticatorCodeAsync(string accountId, string code)
    {
        Interlocked.Increment(ref CodeChecks);
        await Task.Yield();
        OnVerify?.Invoke();
        return code == Code;
    }

    public Task<bool> RedeemRecoveryCodeAsync(string accountId, string code) => Task.FromResult(_recovery.Remove(code));

    public Task<IReadOnlyList<string>> EnableAsync(string accountId)
    {
        accounts.SetTwoFactor(accountId, true);
        return Task.FromResult<IReadOnlyList<string>>(["neu-1", "neu-2"]);
    }

    public Task DisableAsync(string accountId)
    {
        accounts.SetTwoFactor(accountId, false);
        OnChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> RegenerateRecoveryCodesAsync(string accountId) =>
        Task.FromResult<IReadOnlyList<string>>(["frisch-1"]);
}

internal sealed class FakeProfiles(FakeAccounts accounts) : IProfileStore
{
    public string? Name { get; private set; } = "Alt";
    public (string Language, string Theme) Preferences { get; private set; } = ("de", "System");

    public Task<Profile> GetAsync(string accountId) =>
        Task.FromResult(new Profile(accountId, Name, Preferences.Language, Preferences.Theme, ["User"], ColorTheme));

    public Task SetDisplayNameAsync(string accountId, App.Domain.Accounts.DisplayName name)
    {
        Name = name.Value;
        return Task.CompletedTask;
    }

    public string ColorTheme { get; private set; } = "aurora";

    public Task SetPreferencesAsync(string accountId, App.Domain.Accounts.Language language, App.Domain.Accounts.Theme theme,
        App.Domain.Accounts.ColorTheme colorTheme)
    {
        ColorTheme = App.Domain.Accounts.ColorThemes.Code(colorTheme);
        Preferences = (language.Code, theme.ToString());
        return Task.CompletedTask;
    }

    public Task<ChangePasswordOutcome> ChangePasswordAsync(string accountId, string current, string next)
    {
        if (next.Length < 12)
            return Task.FromResult(new ChangePasswordOutcome(ChangePasswordStatus.InvalidPassword, ["password.tooShort"]));
        accounts.SetPassword(accountId, next);
        return Task.FromResult(new ChangePasswordOutcome(ChangePasswordStatus.Changed, []));
    }
}
