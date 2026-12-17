using System.Reflection;
using System.Text.Json;
using App.Application.Abstractions;
using App.Application.Features.Account;

namespace App.Application.Tests;

public class AccountExportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeExport(AccountExportDocument? document) : IAccountExport
    {
        public (string AccountId, DateTimeOffset At)? Asked { get; private set; }

        public Task<AccountExportDocument?> BuildAsync(string accountId, DateTimeOffset now)
        {
            Asked = (accountId, now);
            return Task.FromResult(document);
        }
    }

    internal static AccountExportDocument Sample() => new(Now,
        new("a@example.test", "Anna", "de", "Dark", "Aurora", true, ["Benutzer"], null, null, true),
        [new("Passkey 1", Now.AddDays(-3))],
        [new("Block", Now.AddDays(-2), "target"), new("GrantAdministrator", Now.AddDays(-1), "actor")],
        [new("Confirmation", Now.AddDays(-4)), new("PasswordChanged", Now.AddDays(-1))]);

    [Test]
    public async Task Handler_AsksForTheAccountInTheCommand_AtTheCurrentTime()
    {
        var export = new FakeExport(Sample());

        var document = await ExportAccountHandler.Handle(new("konto-1"), export, new FixedTime());

        await Assert.That(export.Asked).IsEqualTo(("konto-1", Now));
        await Assert.That(document!.Account.Email).IsEqualTo("a@example.test");
        await Assert.That(document.Passkeys.Single().Name).IsEqualTo("Passkey 1");
        await Assert.That(document.AdminLog.Select(e => e.Role)).IsEquivalentTo(["target", "actor"]);
        await Assert.That(document.Messages.Select(m => m.Kind)).IsEquivalentTo(["Confirmation", "PasswordChanged"]);
    }

    [Test]
    public async Task UnknownAccount_HasNoDocument() =>
        await Assert.That(await ExportAccountHandler.Handle(new("weg"), new FakeExport(null), new FixedTime())).IsNull();

    // Keine Geheimnisse, keine Fremdkennungen: schon der Aufbau des Dokuments schließt sie aus.
    [Test]
    public async Task Document_HasNoPlaceForSecretsOrForeignIdentifiers()
    {
        var forbidden = new[]
        {
            "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "AuthenticatorKey", "SharedKey", "RecoveryCode",
            "PublicKey", "CredentialId", "ActorId", "TargetId", "AccountId", "PasskeyId", "Id", "Token", "Password",
        };

        var names = PropertyNames(typeof(AccountExportDocument)).ToList();

        await Assert.That(names.Intersect(forbidden, StringComparer.OrdinalIgnoreCase)).IsEmpty();
        await Assert.That(names.Count).IsGreaterThan(15); // die Prüfung hat das ganze Dokument erfasst
        var json = JsonSerializer.Serialize(Sample(), JsonSerializerOptions.Web);
        await Assert.That(json.ToLowerInvariant()).DoesNotContain("hash");
    }

    private static IEnumerable<string> PropertyNames(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.DeclaringType == type))
        {
            yield return property.Name;
            var inner = property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments()[0] : property.PropertyType;
            if (inner.Namespace == typeof(AccountExportDocument).Namespace)
                foreach (var name in PropertyNames(inner)) yield return name;
        }
    }

    [Test]
    public async Task Command_RevealsNothing_WhenWrittenToALog() =>
        await Assert.That(new ExportAccount("konto-geheim").ToString()).DoesNotContain("konto-geheim");
}
