using App.Domain.Accounts;

namespace App.Domain.Tests;

public class AuthenticatorCodeTests
{
    [Test]
    [Arguments("123456")]
    [Arguments("123 456")]
    [Arguments("123-456")]
    [Arguments(" 012345 ")]
    public async Task SixDigits_WithCommonSeparators_AreAccepted(string input)
    {
        await Assert.That(AuthenticatorCode.TryNormalize(input, out var code)).IsTrue();
        await Assert.That(code.Length).IsEqualTo(6);
        await Assert.That(code.All(char.IsAsciiDigit)).IsTrue();
    }

    // Jede weitere Schreibweise desselben Werts würde die Einmal-Verwendung umgehen.
    [Test]
    [Arguments("0123456")]
    [Arguments("+123456")]
    [Arguments("123456\0")]
    [Arguments("123456\n7")]
    [Arguments("１２３４５６")]
    [Arguments("12345")]
    [Arguments("12345a")]
    [Arguments("")]
    [Arguments(null)]
    public async Task AnythingElse_IsRejected(string? input) =>
        await Assert.That(AuthenticatorCode.TryNormalize(input, out _)).IsFalse();
}
