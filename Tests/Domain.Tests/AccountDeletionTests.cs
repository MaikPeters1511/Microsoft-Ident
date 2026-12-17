using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AccountDeletionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Period_IsFourteenDays() =>
        await Assert.That(AccountDeletion.DueAt(Now)).IsEqualTo(Now.AddDays(14));

    [Test]
    public async Task IsDue_FromTheDueInstant()
    {
        var due = AccountDeletion.DueAt(Now);
        await Assert.That(AccountDeletion.IsDue(due, due.AddTicks(-1))).IsFalse();
        await Assert.That(AccountDeletion.IsDue(due, due)).IsTrue();
    }

    [Test]
    public async Task IsOverdue_OnlyAfterOneHour()
    {
        var due = AccountDeletion.DueAt(Now);
        await Assert.That(AccountDeletion.IsOverdue(due, due.AddMinutes(60))).IsFalse();
        await Assert.That(AccountDeletion.IsOverdue(due, due.AddMinutes(61))).IsTrue();
    }

    [Test]
    [Arguments(false, false, false, DeletionRequestDecision.Apply)]
    [Arguments(false, true, true, DeletionRequestDecision.Apply)]
    [Arguments(false, true, false, DeletionRequestDecision.LastAdministrator)]
    [Arguments(true, true, false, DeletionRequestDecision.AlreadyRequested)]
    [Arguments(true, false, false, DeletionRequestDecision.AlreadyRequested)]
    public async Task Decide(bool already, bool admin, bool other, DeletionRequestDecision expected) =>
        await Assert.That(AccountDeletion.Decide(already, admin, other)).IsEqualTo(expected);

    [Test]
    public async Task BlocksDeletion_OnlyForTheLastAdministrator()
    {
        await Assert.That(AccountDeletion.BlocksDeletion(true, false)).IsTrue();
        await Assert.That(AccountDeletion.BlocksDeletion(true, true)).IsFalse();
        await Assert.That(AccountDeletion.BlocksDeletion(false, false)).IsFalse();
    }

    // Ein Konto mit Passkey oder 2FA muss stark angemeldet sein, ein Konto nur mit Passwort kann es nie.
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, true, true)]
    public async Task SensitiveData_RequiresStrongSignIn_OnlyWithAStrongFactor(bool passkey, bool twoFactor, bool expected) =>
        await Assert.That(FactorProtection.RequiresStrongSignInForSensitiveData(passkey, twoFactor)).IsEqualTo(expected);
}
