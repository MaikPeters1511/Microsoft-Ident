using App.Application.Abstractions;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;

namespace App.Infrastructure.Tests;

/// <summary>Das Token des Widerrufs: echt, unverändert, nicht abgelaufen und für genau dieses Konto.</summary>
public class CancelTokenTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // Token lesen und erzeugen braucht weder Datenbank noch Benutzerverwaltung.
    private static AccountDeletionStore Store(IDataProtectionProvider? protection = null) =>
        new(null!, null!, protection ?? new EphemeralDataProtectionProvider());

    private static DeletionRequest Request(DateTimeOffset due) => new(Guid.NewGuid(), Now, due);

    [Test]
    public async Task Token_RoundTrips_ToTheDeletionIdentifier()
    {
        var store = Store();
        var request = Request(Now.AddDays(14));

        await Assert.That(store.ReadCancelToken("konto-1", store.CreateCancelToken("konto-1", request))).IsEqualTo(request.Id);
    }

    [Test]
    public async Task Token_OfAnotherAccount_IsRejected()
    {
        var store = Store();
        var token = store.CreateCancelToken("konto-1", Request(Now.AddDays(14)));

        await Assert.That(store.ReadCancelToken("konto-2", token)).IsNull();
    }

    [Test]
    public async Task AlteredToken_IsRejected()
    {
        var store = Store();
        var token = store.CreateCancelToken("konto-1", Request(Now.AddDays(14)));
        var altered = (token[0] == 'A' ? "B" : "A") + token[1..];

        await Assert.That(store.ReadCancelToken("konto-1", altered)).IsNull();
        await Assert.That(store.ReadCancelToken("konto-1", token + "x")).IsNull();
        await Assert.That(store.ReadCancelToken("konto-1", "kein-token")).IsNull();
        await Assert.That(store.ReadCancelToken("konto-1", "")).IsNull();
    }

    [Test]
    public async Task Token_AfterTheDueDate_IsRejected()
    {
        var store = Store();
        var token = store.CreateCancelToken("konto-1", Request(Now.AddSeconds(-1))); // schon abgelaufen

        await Assert.That(store.ReadCancelToken("konto-1", token)).IsNull();
    }

    [Test]
    public async Task Token_FromAnotherKeyRing_IsRejected()
    {
        var token = Store().CreateCancelToken("konto-1", Request(Now.AddDays(14)));

        await Assert.That(Store().ReadCancelToken("konto-1", token)).IsNull(); // ein neuer Schlüsselring
    }

    [Test]
    public async Task Token_RevealsNeitherAccountNorIdentifierInPlainText()
    {
        var store = Store();
        var request = Request(Now.AddDays(14));
        var token = store.CreateCancelToken("konto-1", request);

        await Assert.That(token).DoesNotContain("konto-1").And.DoesNotContain(request.Id.ToString("N"));
    }
}
