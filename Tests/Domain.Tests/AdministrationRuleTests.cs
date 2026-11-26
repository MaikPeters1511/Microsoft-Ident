using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AdministrationRuleTests
{
    private static readonly AdminTarget Plain =
        new(Confirmed: true, IsAdministrator: false, Blocked: false, TwoFactorEnabled: false, LockedOut: false,
            HasPasskey: true);

    [Test]
    public async Task EveryAccount_IsUser()
    {
        await Assert.That(AccountRoles.For(false)).IsEquivalentTo(["User"]);
        await Assert.That(AccountRoles.For(true)).IsEquivalentTo(["User", "Administrator"]);
    }

    [Test]
    [Arguments(SignInMethod.Password, false)]
    [Arguments(SignInMethod.PasswordAndSecondFactor, true)]
    [Arguments(SignInMethod.Passkey, true)]
    public async Task OnlyTwoFactorsOrPasskey_AreStrong(SignInMethod method, bool strong) =>
        await Assert.That(SignInStrength.IsStrong(method)).IsEqualTo(strong);

    [Test]
    [Arguments(AdminAction.RevokeAdministrator)]
    [Arguments(AdminAction.Block)]
    [Arguments(AdminAction.ResetTwoFactor)]
    public async Task ActionsAgainstOneself_AreRefused(AdminAction action)
    {
        var self = Plain with { IsAdministrator = true, TwoFactorEnabled = true };

        await Assert.That(AdministrationRules.Decide(action, self, self: true)).IsEqualTo(AdminDecision.Self);
    }

    [Test]
    public async Task AdministratorRole_RequiresConfirmedAccount()
    {
        var decision = AdministrationRules.Decide(
            AdminAction.GrantAdministrator, Plain with { Confirmed = false }, self: false);

        await Assert.That(decision).IsEqualTo(AdminDecision.Unconfirmed);
    }

    [Test]
    [Arguments(AdminAction.GrantAdministrator)]
    [Arguments(AdminAction.Block)]
    public async Task ApplicableAction_IsApplied(AdminAction action) =>
        await Assert.That(AdministrationRules.Decide(action, Plain, self: false)).IsEqualTo(AdminDecision.Apply);

    [Test]
    [Arguments(AdminAction.RevokeAdministrator)]
    [Arguments(AdminAction.Unblock)]
    [Arguments(AdminAction.ResetTwoFactor)]
    public async Task ActionWithoutEffect_ChangesNothing(AdminAction action) =>
        await Assert.That(AdministrationRules.Decide(action, Plain, self: false)).IsEqualTo(AdminDecision.Unchanged);

    [Test]
    public async Task Unblock_AlsoLiftsTheAutomaticLockout() =>
        await Assert.That(AdministrationRules.Decide(AdminAction.Unblock, Plain with { LockedOut = true }, self: false))
            .IsEqualTo(AdminDecision.Apply);

    [Test]
    [Arguments(true, true, false, true)]
    [Arguments(true, false, true, true)]
    [Arguments(true, false, false, false)]
    [Arguments(false, true, true, false)]
    public async Task AdministratorsWithAStrongFactor_AreProtected(
        bool administrator, bool passkey, bool twoFactor, bool expected) =>
        await Assert.That(FactorProtection.RequiresStrongSignIn(administrator, passkey, twoFactor)).IsEqualTo(expected);

    [Test]
    public async Task AdministratorRole_RequiresASecondFactor()
    {
        var bare = Plain with { HasPasskey = false, TwoFactorEnabled = false };

        await Assert.That(AdministrationRules.Decide(AdminAction.GrantAdministrator, bare, self: false))
            .IsEqualTo(AdminDecision.NoStrongFactor);
        await Assert.That(AdministrationRules.Decide(
            AdminAction.GrantAdministrator, bare with { TwoFactorEnabled = true }, self: false))
            .IsEqualTo(AdminDecision.Apply);
    }

    [Test]
    [Arguments(false, AdminDecision.TargetLastFactor)]
    [Arguments(true, AdminDecision.Apply)]
    public async Task TwoFactorOfAnAdministrator_IsOnlyResetWhileAPasskeyRemains(bool passkey, AdminDecision expected)
    {
        var admin = Plain with { IsAdministrator = true, TwoFactorEnabled = true, HasPasskey = passkey };

        await Assert.That(AdministrationRules.Decide(AdminAction.ResetTwoFactor, admin, self: false))
            .IsEqualTo(expected);
    }

    [Test]
    [Arguments(true, 0, false, true)]
    [Arguments(true, 1, false, false)]
    [Arguments(true, 0, true, false)]
    [Arguments(false, 0, false, false)]
    public async Task AdministratorsKeepASecondFactor(bool administrator, int passkeys, bool twoFactor, bool refused) =>
        await Assert.That(FactorProtection.WouldRemoveLastFactor(administrator, passkeys, twoFactor)).IsEqualTo(refused);

    [Test]
    public async Task Confirmation_IsOnlyResentToUnconfirmedAccounts()
    {
        await Assert.That(AdministrationRules.Decide(AdminAction.ResendConfirmation, Plain, self: false))
            .IsEqualTo(AdminDecision.NotApplicable);
        await Assert.That(AdministrationRules.Decide(
            AdminAction.ResendConfirmation, Plain with { Confirmed = false }, self: false))
            .IsEqualTo(AdminDecision.Apply);
    }
}
