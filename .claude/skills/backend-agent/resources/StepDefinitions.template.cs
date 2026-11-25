// Reqnroll mit TUnit-Runner (Paket Reqnroll.TUnit).
using Reqnroll;

namespace App.Specs.Steps;

// Pro Scenario neu erzeugt und per Constructor Injection geteilt – keine statischen Felder.
public class [Name]ScenarioContext
{
    public string? LastError { get; set; }
}

[Binding]
public class [Name]Steps([Name]ScenarioContext context)
{
    [Given("[fachliche Ausgangslage]")]
    public Task GivenInitialState() => throw new PendingStepException();

    [When("[Aktion der Rolle]")]
    public Task WhenActionIsPerformed() => throw new PendingStepException();

    [Then("die Aktion wird abgelehnt mit {string}")]
    public async Task ThenActionIsRejected(string reason) =>
        await Assert.That(context.LastError).IsEqualTo(reason);
}
