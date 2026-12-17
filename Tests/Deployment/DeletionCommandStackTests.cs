using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace App.Deployment.Tests;

/// <summary>
/// Löschen und Prüfen im Zielbetrieb, mit der echten Datenbank: Dort gibt es genau einen Administrator, was die
/// gemeinsame Testumgebung der Specs nicht hergibt.
/// </summary>
[NotInParallel]
public class DeletionCommandStackTests
{
    private const string Command = "account-deletions-check";
    private const string ClearDeletions =
        "UPDATE \"AspNetUsers\" SET \"DeletionRequestedAt\" = NULL, \"DeletionDueAt\" = NULL, \"DeletionId\" = NULL";

    private static Task<CommandResult> CheckAsync(Stack stack) =>
        stack.ComposeAsync(["exec", "-T", "api", "dotnet", "/app/Api.dll", Command]);

    private static async Task<int> CountAsync(Stack stack, string sql) =>
        int.Parse(await DatabaseTests.AdminSqlAsync(stack, sql));

    private static async Task EventuallyAsync(Func<Task<bool>> condition, string what, TimeSpan patience)
    {
        var deadline = DateTime.UtcNow + patience;
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Nicht eingetreten: {what}");
            await Task.Delay(2000);
        }
    }

    // "Keine überfälligen Löschungen", "Letzter Administrator beantragt die Löschung",
    // "Der andere Administrator ist inzwischen weg", "Überfällige Löschung wird gemeldet",
    // "Letzter Administrator wird gemeldet"
    [Test]
    public async Task LastAdministrator_IsRefused_AndKept_WhenItsDeletionComesDue()
    {
        var stack = await Stack.GetAsync();
        await stack.RecreateApiAsync();
        var admin = await AdminAccount.GetAsync();
        await DatabaseTests.AdminSqlAsync(stack, ClearDeletions);

        var clean = await CheckAsync(stack);
        await Assert.That(clean.Code).IsEqualTo(0);
        await Assert.That(clean.Output).Contains("in Ordnung");

        using (var visitor = await admin.SignInAsync(stack))
        {
            var refused = await visitor.PostAsync("/api/account/deletion", new { });
            await Assert.That(refused.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
            await Assert.That(await refused.Content.ReadAsStringAsync()).Contains("deletion.last_administrator");
        }

        try
        {
            // Wie nach einem Eingriff in der Datenbank: Die Löschung ist vorgemerkt und fällig, obwohl der Antrag abgelehnt worden wäre.
            await DatabaseTests.AdminSqlAsync(stack, $"""
                UPDATE "AspNetUsers" SET "DeletionRequestedAt" = now() - interval '15 days',
                "DeletionDueAt" = now() - interval '2 hours', "DeletionId" = gen_random_uuid()
                WHERE "NormalizedEmail" = upper('{AdminAccount.Address}')
                """);

            var overdue = await CheckAsync(stack);
            await Assert.That(overdue.Code).IsEqualTo(1);
            await Assert.That(overdue.Output).Contains("Überfällige Löschungen: 1").And.Contains("älteste 1");
            await Assert.That(overdue.Output).DoesNotContain("@").And.DoesNotContain(AdminAccount.Address);

            // Der Dienst läuft kurz nach dem Start und löscht den letzten Administrator trotzdem nicht.
            await stack.RecreateApiAsync();
            await Task.Delay(TimeSpan.FromSeconds(100));
            await Assert.That(await CountAsync(stack,
                $"SELECT count(*) FROM \"AspNetUsers\" WHERE \"NormalizedEmail\" = upper('{AdminAccount.Address}')")).IsEqualTo(1);
            await Assert.That((await CheckAsync(stack)).Code).IsEqualTo(1);
        }
        finally
        {
            await DatabaseTests.AdminSqlAsync(stack, ClearDeletions); // der Administrator dient anderen Tests
        }
    }

    // "Nachholen nach Ausfall" und "Konto wird gelöscht": keine offene Nachricht an das Konto bleibt gespeichert,
    // außer der Abschlussnachricht.
    [Test]
    public async Task DueAccount_IsDeletedAfterARestart_AndItsPendingMessagesAreDiscarded()
    {
        var stack = await Stack.GetAsync();
        await stack.StartMailAsync();
        await stack.RecreateApiAsync();
        using var visitor = new Visitor(stack);
        var address = Visitor.NewAddress();
        await visitor.CreateAccountAsync(address);
        (await visitor.SignInAsync(address)).EnsureSuccessStatusCode();
        await stack.StopMailAsync(); // ab jetzt bleibt jede Nachricht liegen
        try
        {
            await Assert.That((await visitor.PostAsync("/api/account/deletion", new { })).StatusCode)
                .IsEqualTo(HttpStatusCode.NoContent);
            await EventuallyAsync(async () => (await StoredAsync(stack)).Contains(address),
                "wartende Nachricht", TimeSpan.FromMinutes(1));
            await DatabaseTests.AdminSqlAsync(stack,
                $"UPDATE \"AspNetUsers\" SET \"DeletionDueAt\" = now() - interval '2 minutes' WHERE \"NormalizedEmail\" = upper('{address}')");

            // Ein Ausfall: Die API wird neu erstellt, der Dienst holt die Löschung kurz nach dem Start nach.
            await stack.RecreateApiAsync();
            await EventuallyAsync(async () => await CountAsync(stack,
                $"SELECT count(*) FROM \"AspNetUsers\" WHERE \"NormalizedEmail\" = upper('{address}')") == 0,
                "Konto gelöscht", TimeSpan.FromMinutes(3));

            var stored = await StoredAsync(stack);
            await Assert.That(Regex.Matches(stored, Regex.Escape(address)).Count).IsEqualTo(1); // nur die Abschlussnachricht
            await Assert.That(stored).Contains("\"kind\":19");
        }
        finally
        {
            await stack.StartMailAsync();
        }
    }

    /// <summary>Alles, was zur Zustellung gespeichert ist, einschließlich der binär gespeicherten Inhalte.</summary>
    private static async Task<string> StoredAsync(Stack stack)
    {
        var dump = await stack.RequireAsync("exec", "-T", "db", "pg_dump", "-U", "postgres", "-d", "appdb",
            "--data-only", "--column-inserts", "--table=public.wolverine_*");
        var decoded = Regex.Matches(dump, @"'\\x(?<hex>[0-9a-f]+)'")
            .Select(m => Encoding.Latin1.GetString(Convert.FromHexString(m.Groups["hex"].Value)));
        return dump + string.Join('\n', decoded);
    }
}
