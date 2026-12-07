using App.Infrastructure;
using App.Infrastructure.Database;
using App.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace App.Api.Operations;

/// <summary>Befehl für den Betrieb, im Container der API. Von außen nicht erreichbar.</summary>
public static class SessionCommands
{
    public static readonly string[] Names = ["sessions-end-all"];

    public static async Task<int> RunAsync(IConfiguration configuration, TextWriter? output = null)
    {
        output ??= Console.Out;
        try
        {
            var services = new ServiceCollection().AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("appdb")));
            services.AddAccountIdentity();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var count = await AllSessions.EndAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            await output.WriteLineAsync(
                $"Sitzungen beendet. Konten: {count}. Lesen ist noch höchstens 1 Minute möglich.");
            return 0;
        }
        catch (Exception e)
        {
            await output.WriteLineAsync($"Beenden der Sitzungen nicht möglich: {Commands.Describe(e)}");
            return 2;
        }
    }
}
