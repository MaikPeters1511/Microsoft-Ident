using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Session;
using App.Application.Features.TwoFactor;

namespace App.Application.Tests;

public class SecondFactorTests
{
    private const string Right = "ein-langes-passwort";
    private const string Id = "a@example.test";
    private readonly FakeAccounts _accounts = new();
    private readonly FakeSecondFactor _factor;
    private readonly RecordingOutbox _outbox = new();
    private readonly FakeAdministration _store = new();

    public SecondFactorTests()
    {
        _factor = new(_accounts);
        _accounts.Add(Id, Right, confirmed: true);
        _store.Add(Id, a => a.Passkeys = 0);
        _factor.OnChanged = () => _store.Accounts[Id].TwoFactor = false;
    }

    private Task<DisableTwoFactorStatus> Disable() =>
        DisableTwoFactorHandler.Handle(new(Id), _accounts, _accounts, _store, _factor, _outbox);

    private void Enable()
    {
        _accounts.SetTwoFactor(Id, true);
        _store.Accounts[Id].TwoFactor = true;
    }

    private Task<SignInOutcome> Password(string password = Right) =>
        SignInWithPasswordHandler.Handle(new(Id, password), _accounts, _accounts, _outbox, new FakeUnknownSignIns(_accounts), Slots.None);

    private Task<bool> Code(string? code, bool recovery = false, string? id = Id) =>
        SignInWithSecondFactorHandler.Handle(new(id, "", code, recovery), _accounts, _accounts, _factor, _outbox, Slots.None);

    private static string Name(SignInOutcome outcome) => outcome switch
    {
        SignInAllowed => "allowed",
        SignInDenied => "denied",
        SecondFactorRequired => "second-factor",
    };

    [Test]
    public async Task RightPassword_With2FA_NeverStartsASession()
    {
        Enable();
        await Assert.That(Name(await Password())).IsEqualTo("second-factor");
    }

    // Sonst ließe sich der Zähler mit dem bekannten Passwort immer wieder zurücksetzen.
    [Test]
    public async Task PasswordSuccess_DoesNotResetCodeFailures_With2FA()
    {
        Enable();
        for (var i = 0; i < 4; i++) await Code("000000");

        await Password();
        await Code("000000");

        await Assert.That(await Code(FakeSecondFactor.Code)).IsFalse();
        await Assert.That(Name(await Password())).IsEqualTo("denied");
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.LockedOut)).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteSignIn_ResetsFailures()
    {
        Enable();
        for (var i = 0; i < 4; i++) await Code("000000");

        await Assert.That(await Code(FakeSecondFactor.Code)).IsTrue();
        await Assert.That(_accounts.Failures(Id)).IsEqualTo(0);
    }

    [Test]
    public async Task ParallelWrongCodes_AreCheckedAtMostFiveTimes()
    {
        Enable();

        await Task.WhenAll(Enumerable.Range(0, 18).Select(_ => Code("000000")));

        await Assert.That(_factor.CodeChecks).IsEqualTo(5);
    }

    [Test]
    public async Task RecoveryCode_WorksOnce()
    {
        Enable();
        await Assert.That(await Code("code-1", recovery: true)).IsTrue();
        await Assert.That(await Code("code-1", recovery: true)).IsFalse();
    }

    [Test]
    [Arguments(null, Id)]
    [Arguments("", Id)]
    [Arguments(FakeSecondFactor.Code, null)]
    [Arguments(FakeSecondFactor.Code, "unbekannt@example.test")]
    public async Task MissingCodeOrPendingAccount_IsRejected_WithoutCheck(string? code, string? id)
    {
        Enable();
        await Assert.That(await Code(code, id: id)).IsFalse();
        await Assert.That(_factor.CodeChecks).IsEqualTo(0);
    }

    [Test]
    public async Task SecondFactor_IsRejected_ForAccountWithout2FA() =>
        await Assert.That(await Code(FakeSecondFactor.Code)).IsFalse();

    [Test]
    public async Task Setup_IsOnlyPossible_WhileDisabled()
    {
        await Assert.That(await BeginSetupHandler.Handle(new(Id), _accounts, _factor)).IsNotNull();
        Enable();
        await Assert.That(await BeginSetupHandler.Handle(new(Id), _accounts, _factor)).IsNull();
    }

    [Test]
    public async Task Enable_WithWrongCode_StaysDisabled_AndSilent()
    {
        var codes = await EnableTwoFactorHandler.Handle(new(Id, "000000"), _accounts, _accounts, _factor, _outbox, Slots.None);

        await Assert.That(codes).IsNull();
        await Assert.That(_accounts.HasTwoFactor(Id)).IsFalse();
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Enable_Disable_AndNewCodes_NotifyTheOwner()
    {
        var codes = await EnableTwoFactorHandler.Handle(new(Id, FakeSecondFactor.Code), _accounts, _accounts, _factor, _outbox, Slots.None);
        await Assert.That(codes!.Count).IsEqualTo(2);
        _store.Accounts[Id].TwoFactor = true;

        await Assert.That(await RegenerateRecoveryCodesHandler.Handle(new(Id), _accounts, _factor, _outbox)).IsNotNull();
        await Assert.That(await Disable()).IsEqualTo(DisableTwoFactorStatus.Disabled);
        await Assert.That(await Disable()).IsEqualTo(DisableTwoFactorStatus.NotEnabled);
        await Assert.That(await RegenerateRecoveryCodesHandler.Handle(new(Id), _accounts, _factor, _outbox)).IsNull();

        await Assert.That(_outbox.Sent.Select(m => m.Kind)).IsEquivalentTo(
        [
            AccountMailKind.TwoFactorEnabled, AccountMailKind.RecoveryCodesRegenerated, AccountMailKind.TwoFactorDisabled,
        ]);
    }

    [Test]
    [Arguments(0, DisableTwoFactorStatus.LastFactor)]
    [Arguments(1, DisableTwoFactorStatus.Disabled)]
    public async Task Administrator_DisablesTwoFactor_OnlyWhileAPasskeyRemains(int passkeys, DisableTwoFactorStatus expected)
    {
        Enable();
        var account = _store.Accounts[Id];
        (account.IsAdministrator, account.Passkeys) = (true, passkeys);

        await Assert.That(await Disable()).IsEqualTo(expected);

        await Assert.That(_accounts.HasTwoFactor(Id)).IsEqualTo(expected == DisableTwoFactorStatus.LastFactor);
        await Assert.That(_outbox.Sent.Count).IsEqualTo(expected == DisableTwoFactorStatus.Disabled ? 1 : 0);
    }
}
