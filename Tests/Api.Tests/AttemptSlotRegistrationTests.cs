using App.Application.Features.Session;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace App.Api.Tests;

public class AttemptSlotRegistrationTests
{
    // Ein zu kurzes oder abgeschaltetes Fenster fiele in keinem fachlichen Test auf.
    [Test]
    public async Task Application_UsesASlotOf100Milliseconds()
    {
        await using var factory = new WebApplicationFactory<Program>();

        var slot = factory.Services.GetRequiredService<AttemptSlot>();

        await Assert.That(slot.Duration).IsEqualTo(TimeSpan.FromMilliseconds(100));
    }
}
