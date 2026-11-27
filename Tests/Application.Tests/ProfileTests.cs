using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Profile;

namespace App.Application.Tests;

public class ProfileTests
{
    private const string Old = "ein-langes-passwort";
    private const string New = "ein-neues-langes-passwort";
    private const string Id = "a@example.test";
    private readonly FakeAccounts _accounts = new();
    private readonly FakeProfiles _profiles;
    private readonly RecordingOutbox _outbox = new();

    public ProfileTests()
    {
        _profiles = new(_accounts);
        _accounts.Add(Id, Old, confirmed: true);
    }

    private Task<ChangePasswordOutcome> Change(string? current, string? next) =>
        ChangePasswordHandler.Handle(new(Id, current, next), _accounts, _accounts, _profiles, _outbox, Slots.None);

    [Test]
    public async Task TooLongDisplayName_KeepsTheOldOne()
    {
        var accepted = await UpdateDisplayNameHandler.Handle(new(Id, new string('a', 51)), _profiles);

        await Assert.That(accepted).IsFalse();
        await Assert.That(_profiles.Name).IsEqualTo("Alt");
    }

    [Test]
    [Arguments("fr", "dark", "forest")]
    [Arguments("de", "bunt", "forest")]
    [Arguments("de", "7", "forest")]
    [Arguments("en", "dark", "neon")]
    [Arguments("en", "dark", "Forest")]
    [Arguments("en", "dark", null)]
    [Arguments(null, null, null)]
    public async Task UnknownPreferences_AreRejected_AndChangeNothing(string? language, string? theme, string? colorTheme)
    {
        await Assert.That(await UpdatePreferencesHandler.Handle(new(Id, language, theme, colorTheme), _profiles)).IsFalse();
        await Assert.That(_profiles.Preferences).IsEqualTo(("de", "System"));
        await Assert.That(_profiles.ColorTheme).IsEqualTo("aurora");
    }

    [Test]
    public async Task KnownPreferences_AreStored()
    {
        await Assert.That(await UpdatePreferencesHandler.Handle(new(Id, "en", "dark", "forest"), _profiles)).IsTrue();
        await Assert.That(_profiles.Preferences).IsEqualTo(("en", "Dark"));
        await Assert.That(_profiles.ColorTheme).IsEqualTo("forest");
    }

    [Test]
    public async Task WrongCurrentPassword_ChangesNothing_AndCounts()
    {
        var outcome = await Change("falsch-falsch", New);

        await Assert.That(outcome.Status).IsEqualTo(ChangePasswordStatus.WrongPassword);
        await Assert.That(_accounts.PasswordOf(Id)).IsEqualTo(Old);
        await Assert.That(_accounts.Failures(Id)).IsEqualTo(1);
    }

    [Test]
    public async Task LockedAccount_CannotChangeThePassword()
    {
        for (var i = 0; i < 5; i++) await Change("falsch-falsch", New);

        await Assert.That((await Change(Old, New)).Status).IsEqualTo(ChangePasswordStatus.WrongPassword);
    }

    [Test]
    public async Task Change_AppliesTheNewPassword_AndNotifies()
    {
        await Assert.That((await Change(Old, New)).Status).IsEqualTo(ChangePasswordStatus.Changed);
        await Assert.That(_accounts.PasswordOf(Id)).IsEqualTo(New);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.PasswordChanged);
    }
}
