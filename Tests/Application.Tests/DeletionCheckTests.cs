using App.Application.Abstractions;
using App.Application.Features.Account;

namespace App.Application.Tests;

public class DeletionCheckTests
{
    // "Keine überfälligen Löschungen"
    [Test]
    public async Task OnlyRunningPeriods_AreHealthy()
    {
        var (healthy, lines) = DeletionCheck.Evaluate(new(Pending: 3, Overdue: []));

        await Assert.That(healthy).IsTrue();
        await Assert.That(lines.Single()).Contains("in Ordnung").And.Contains("3");
    }

    [Test]
    public async Task NoAccounts_AreHealthy() =>
        await Assert.That(DeletionCheck.Evaluate(new(0, [])).Healthy).IsTrue();

    // "Überfällige Löschung wird gemeldet" und "Letzter Administrator wird gemeldet": Beides sind Konten, die nach
    // einer Stunde noch nicht gelöscht sind.
    [Test]
    public async Task OverdueDeletions_AreReported_WithCountAndAge()
    {
        var (healthy, lines) = DeletionCheck.Evaluate(new(Pending: 4, Overdue: [TimeSpan.FromMinutes(90), TimeSpan.FromHours(5)]));

        await Assert.That(healthy).IsFalse();
        await Assert.That(lines.Single()).Contains("Überfällige Löschungen: 2").And.Contains("älteste 300 min");
    }

    [Test]
    public async Task Output_NamesNoAddressAndNoIdentifier()
    {
        var (_, lines) = DeletionCheck.Evaluate(new(1, [TimeSpan.FromHours(2)]));

        await Assert.That(string.Join(" ", lines)).DoesNotContain("@");
        await Assert.That(typeof(DeletionReport).GetProperties().Select(p => p.Name)).IsEquivalentTo(["Pending", "Overdue"]);
    }
}
