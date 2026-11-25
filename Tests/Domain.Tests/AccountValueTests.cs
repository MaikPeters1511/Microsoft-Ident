using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AccountValueTests
{
    [Test]
    [Arguments("  Maria@Example.test ", "Maria@Example.test")]
    public async Task ValidAddress_IsTrimmed(string input, string expected)
    {
        await Assert.That(EmailAddress.TryCreate(input, out var email)).IsTrue();
        await Assert.That(email.Value).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("ohne-at")]
    [Arguments("a@")]
    [Arguments("a b@example.test")]
    [Arguments("Name <a@example.test>")]
    [Arguments("a@example.test\r\nBcc: x@example.test")]
    public async Task InvalidAddress_IsRejected(string? input) =>
        await Assert.That(EmailAddress.TryCreate(input, out _)).IsFalse();

    [Test]
    [Arguments("en", "en")]
    [Arguments("EN-us", "en")]
    [Arguments("de", "de")]
    [Arguments("fr", "de")]
    [Arguments(null, "de")]
    public async Task Language_FallsBackToGerman(string? input, string expected) =>
        await Assert.That(Language.From(input).Code).IsEqualTo(expected);
}
