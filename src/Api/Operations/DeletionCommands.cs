using App.Application.Features.Account;
using App.Infrastructure;
using App.Infrastructure.Database;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Api.Operations;

/// <summary>Befehl für den Betrieb, im Container der API. Von außen nicht erreichbar.</summary>
public static class DeletionCommands
{
    public static readonly string[] Names = ["account-deletions-check"];

    /// <returns>0: nichts zu melden. 1: Löschungen sind überfällig. 2: Die Prüfung ist nicht möglich.</returns>
    public static async Task<int> RunAsync(IConfiguration configuration, TextWriter? output = null, TimeProvider? time = null)
    {
        output ??= Console.Out;
        time ??= TimeProvider.System;
        try
        {
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("appdb")));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var report = await DeletionReports.BuildAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), time.GetUtcNow());
            var (healthy, lines) = DeletionCheck.Evaluate(report);
            foreach (var line in lines) await output.WriteLineAsync(line);
            return healthy ? 0 : 1;
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Prüfung nicht möglich: {Commands.Describe(e)}");
            return 2;
        }
    }
}
