using App.Domain.Accounts;

namespace App.Domain.Tests;

public class PasskeyRuleTests
{
    [Test]
    public async Task Name_IsTrimmed_AndAllowsFiftyCharacters()
    {
        await Assert.That(PasskeyName.TryCreate("  Laptop ", out var name)).IsTrue();
        await Assert.That(name.Value).IsEqualTo("Laptop");
        await Assert.That(PasskeyName.TryCreate(new string('a', 50), out _)).IsTrue();
        await Assert.That(PasskeyName.TryCreate(new string('a', 51), out _)).IsFalse();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("a‮b")]
    public async Task EmptyOrDisguisedName_IsRejected(string? input) =>
        await Assert.That(PasskeyName.TryCreate(input, out _)).IsFalse();

    [Test]
    [Arguments(0, true)]
    [Arguments(9, true)]
    [Arguments(10, false)]
    public async Task AtMostTenPasskeys(int existing, bool allowed) =>
        await Assert.That(PasskeyLimit.CanAdd(existing)).IsEqualTo(allowed);
}
