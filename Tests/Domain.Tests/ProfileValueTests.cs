using App.Domain.Accounts;

namespace App.Domain.Tests;

public class ProfileValueTests
{
    [Test]
    [Arguments("  Maria ", "Maria")]
    [Arguments(null, null)]
    [Arguments("", null)]
    [Arguments("   ", null)]
    public async Task DisplayName_IsTrimmed_AndOptional(string? input, string? expected)
    {
        await Assert.That(DisplayName.TryCreate(input, out var name)).IsTrue();
        await Assert.That(name.Value).IsEqualTo(expected);
    }

    [Test]
    public async Task DisplayName_AllowsAtMostFiftyCharacters()
    {
        await Assert.That(DisplayName.TryCreate(new string('a', 50), out _)).IsTrue();
        await Assert.That(DisplayName.TryCreate(new string('a', 51), out _)).IsFalse();
    }

    [Test]
    [Arguments("a\nb")]
    [Arguments("a‮b")]
    [Arguments("a​b")]
    public async Task DisplayName_RejectsControlAndFormatCharacters(string input) =>
        await Assert.That(DisplayName.TryCreate(input, out _)).IsFalse();

    [Test]
    [Arguments(0, true)]
    [Arguments(300, true)]
    [Arguments(301, false)]
    [Arguments(-1, false)]
    public async Task Authentication_IsRecentForFiveMinutes(int ageInSeconds, bool expected)
    {
        var now = new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

        await Assert.That(RecentAuthentication.IsRecent(now.AddSeconds(-ageInSeconds), now)).IsEqualTo(expected);
    }
}
