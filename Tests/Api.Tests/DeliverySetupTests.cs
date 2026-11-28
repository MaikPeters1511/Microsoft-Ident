using App.Api.Delivery;
using App.Application.Features.Mail;
using JasperFx;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.CompilerServices;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.Runtime;

namespace App.Api.Tests;

public class DeliverySetupTests
{
    [Test]
    public async Task Storage_UsesTheSpecifiedPeriods()
    {
        var options = new WolverineOptions();

        options.UseStorage("Host=db;Username=a;Password=b", createStorage: false);

        var durability = options.Durability;
        await Assert.That(options.AutoBuildMessageStorageOnStartup).IsEqualTo(AutoCreate.None);
        await Assert.That(durability.Mode).IsEqualTo(DurabilityMode.Solo);
        await Assert.That(durability.DeadLetterQueueExpirationEnabled).IsTrue();
        await Assert.That(durability.DeadLetterQueueExpiration).IsEqualTo(TimeSpan.FromDays(7));
        // Zugestelltes ist spätestens nach einer Stunde gelöscht.
        await Assert.That(durability.KeepAfterMessageHandling + durability.HandledMessageCleanupPollingTime)
            .IsLessThan(TimeSpan.FromHours(1));
    }

    // Jede Nachrichtenart: Nur die Mail darf auf einem dauerhaften Weg liegen.
    [Test]
    public async Task OnlyAccountMail_IsDurable()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var runtime = factory.Services.GetRequiredService<IWolverineRuntime>();
        using var scope = factory.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
        var durable = new List<string>();
        var types = typeof(AccountMail).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))
            .SelectMany(t => t.GetMethods().Where(m => m.Name == "Handle" && m.IsStatic))
            .Select(m => m.GetParameters()[0].ParameterType).Distinct().ToList();

        foreach (var type in types)
            foreach (var envelope in bus.PreviewSubscriptions(RuntimeHelpers.GetUninitializedObject(type)))
                if (runtime.Endpoints.EndpointFor(envelope.Destination!)!.Mode == EndpointMode.Durable)
                    durable.Add(type.Name);

        await Assert.That(types.Count).IsGreaterThan(25);
        await Assert.That(string.Join(",", durable.Distinct())).IsEqualTo(nameof(AccountMail));
    }
}
