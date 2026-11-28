using App.Application.Features.Delivery;

namespace App.Application.Tests;

public class DeliveryReportTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static DeliveryItem Item(string kind, int minutes) => new(kind, Now.AddMinutes(-minutes));

    [Test]
    public async Task NothingFailedOrStuck_IsHealthy()
    {
        var (healthy, _) = DeliveryReport.Evaluate(new([Item("LockedOut", 15)], [], []), Now);

        await Assert.That(healthy).IsTrue();
    }

    [Test]
    public async Task MailOpenForMoreThan15Minutes_IsReported()
    {
        var (healthy, lines) = DeliveryReport.Evaluate(new([Item("PasswordReset", 16)], [], []), Now);

        await Assert.That(healthy).IsFalse();
        await Assert.That(string.Join('\n', lines)).Contains("PasswordReset: 1").And.Contains("16 min");
    }

    [Test]
    public async Task Failures_AreCountedByKind_WithTheOldestAge()
    {
        var (healthy, lines) = DeliveryReport.Evaluate(new([],
            [Item("PasskeyAdded", 5), Item("PasskeyAdded", 90)], [Item("TimeoutException", 2)]), Now);

        await Assert.That(healthy).IsFalse();
        var text = string.Join('\n', lines);
        await Assert.That(text).Contains("Gescheiterte Nachrichten, PasskeyAdded: 2, älteste 90 min");
        await Assert.That(text).Contains("Gescheiterte Registrierungen, TimeoutException: 1, älteste 2 min");
    }
}
