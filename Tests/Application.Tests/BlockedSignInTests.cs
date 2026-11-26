using App.Application.Features.Passkeys;
using App.Application.Features.Session;

namespace App.Application.Tests;

public class BlockedSignInTests
{
    private const string Email = "gesperrt@example.test";
    private const string Password = "ein-langes-passwort";

    private static FakeAccounts Blocked(bool confirmed = true)
    {
        var accounts = new FakeAccounts();
        accounts.Add(Email, Password, confirmed);
        accounts.SetBlocked(Email);
        return accounts;
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Password_OfBlockedAccount_LooksLikeWrongCredentials(bool confirmed, bool twoFactor)
    {
        var accounts = Blocked(confirmed);
        accounts.SetTwoFactor(Email, twoFactor);

        var outcome = await SignInWithPasswordHandler.Handle(
            new(Email, Password), accounts, accounts, new RecordingOutbox(), new FakeUnknownSignIns(accounts), Slots.None);

        await Assert.That(outcome is SignInDenied).IsTrue();
    }

    [Test]
    public async Task SecondFactor_OfBlockedAccount_IsRefused()
    {
        var accounts = Blocked();
        accounts.SetTwoFactor(Email, true);
        var factor = new FakeSecondFactor(accounts);

        var passed = await SignInWithSecondFactorHandler.Handle(
            new(Email, "", FakeSecondFactor.Code, false), accounts, accounts, factor, new RecordingOutbox(), Slots.None);

        await Assert.That(passed).IsFalse();
        await Assert.That(factor.CodeChecks).IsEqualTo(0);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BlockTakingEffectDuringSignIn_IsRespected(bool secondFactor)
    {
        var accounts = new FakeAccounts();
        accounts.Add(Email, Password, confirmed: true);
        accounts.SetTwoFactor(Email, secondFactor);
        accounts.OnExclusive = () => accounts.SetBlocked(Email);

        var signedIn = secondFactor
            ? await SignInWithSecondFactorHandler.Handle(new(Email, "", FakeSecondFactor.Code, false), accounts, accounts,
                new FakeSecondFactor(accounts), new RecordingOutbox(), Slots.None)
            : (await SignInWithPasswordHandler.Handle(
                new(Email, Password), accounts, accounts, new RecordingOutbox(), new FakeUnknownSignIns(accounts), Slots.None))
                is SignInAllowed;

        await Assert.That(signedIn).IsFalse();
    }

    [Test]
    public async Task Passkey_OfBlockedAccount_IsRefused()
    {
        var accounts = Blocked();
        var passkeys = new FakePasskeys { AssertionAccount = Email };

        var accountId = await SignInWithPasskeyHandler.Handle(new("gueltig"), accounts, passkeys);

        await Assert.That(accountId).IsNull();
    }
}
