using System.Net;

namespace App.Deployment.Tests;

[NotInParallel]
public class SessionCommandStackTests
{
    [Test]
    public async Task EndAll_SignsEveryoneOut_AndNewSignInsWork()
    {
        var stack = await Stack.GetAsync();
        await stack.RecreateApiAsync(); // frisches Kontingent
        var addresses = new[] { Visitor.NewAddress(), Visitor.NewAddress() };
        var visitors = addresses.Select(_ => new Visitor(stack)).ToList();
        for (var i = 0; i < addresses.Length; i++)
        {
            await visitors[i].CreateAccountAsync(addresses[i]);
            (await visitors[i].SignInAsync(addresses[i])).EnsureSuccessStatusCode();
        }
        // Getrennt gelesen: Zusammengesetzt fiele nicht auf, wenn sich nur einer der beiden änderte.
        async Task<string[]> StampsAsync(string column) => (await DatabaseTests.AdminSqlAsync(stack,
            $"SELECT string_agg(\"{column}\", ',' ORDER BY \"Id\") FROM \"AspNetUsers\"")).Split(',');
        var (security, concurrency) = (await StampsAsync("SecurityStamp"), await StampsAsync("ConcurrencyStamp"));
        var accounts = await DatabaseTests.AdminSqlAsync(stack, "SELECT count(*) FROM \"AspNetUsers\"");

        var result = await stack.ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", "sessions-end-all"]);

        await Assert.That(result.Code).IsEqualTo(0);
        await Assert.That(result.Output).Contains($"Konten: {accounts}");
        await Assert.That(result.Output).DoesNotContain("@").And.DoesNotContain(addresses[0]);
        // Beide Stempel jedes Kontos sind neu: Eine laufende Anfrage kann den alten Stand nicht zurückschreiben.
        var (newSecurity, newConcurrency) = (await StampsAsync("SecurityStamp"), await StampsAsync("ConcurrencyStamp"));
        await Assert.That(newSecurity.Length).IsEqualTo(security.Length);
        await Assert.That(newSecurity.Intersect(security)).IsEmpty();
        await Assert.That(newConcurrency.Length).IsEqualTo(concurrency.Length);
        await Assert.That(newConcurrency.Intersect(concurrency)).IsEmpty();
        await Assert.That((await DatabaseTests.AdminSqlAsync(stack,
            "SELECT count(*) FROM \"AspNetUsers\" WHERE \"ConcurrencyStamp\" IS NULL OR \"SecurityStamp\" IS NULL"))).IsEqualTo("0");
        await Task.Delay(TimeSpan.FromSeconds(61)); // im Betrieb prüft die API jede Minute
        foreach (var visitor in visitors)
            await Assert.That((await visitor.GetAsync("/api/auth/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That((await visitors[0].SignInAsync(addresses[0])).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        visitors.ForEach(v => v.Dispose());
    }
}
