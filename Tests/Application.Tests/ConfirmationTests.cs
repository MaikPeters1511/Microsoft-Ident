using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;

namespace App.Application.Tests;

public class ConfirmationTests
{
    private const string Right = "ein-langes-passwort";
    private const string Address = "a@example.test";
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();

    public ConfirmationTests() => _accounts.Add(Address, Right, confirmed: false);

    private Task<ConfirmEmailStatus> Confirm(string? token, string? password, string? id = Address) =>
        ConfirmEmailHandler.Handle(new(id, token, password), _accounts, _accounts, _outbox, Slots.None);

    private async Task<bool> IsConfirmed() => (await _accounts.FindByIdAsync(Address))!.Confirmed;

    [Test]
    public async Task LinkAndPassword_Confirm()
    {
        await Assert.That(await Confirm("tok", Right)).IsEqualTo(ConfirmEmailStatus.Confirmed);
        await Assert.That(await IsConfirmed()).IsTrue();
    }

    // Schutz vor Übernahme durch Vorab-Registrierung: Der Link allein genügt nicht.
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("nicht-das-gewaehlte-passwort")]
    public async Task LinkWithoutRightPassword_DoesNotConfirm(string? password)
    {
        await Assert.That(await Confirm("tok", password)).IsEqualTo(ConfirmEmailStatus.WrongPassword);
        await Assert.That(await IsConfirmed()).IsFalse();
    }

    [Test]
    [Arguments("falsch", Address)]
    [Arguments(null, Address)]
    [Arguments("tok", "unbekannt@example.test")]
    [Arguments("tok", null)]
    public async Task InvalidLink_NeverChecksOrCountsThePassword(string? token, string? id)
    {
        await Assert.That(await Confirm(token, "geraten-geraten", id)).IsEqualTo(ConfirmEmailStatus.InvalidLink);
        await Assert.That(_accounts.Failures(Address)).IsEqualTo(0);
    }

    [Test]
    public async Task WrongPasswords_CountTowardsLockout()
    {
        for (var i = 0; i < 5; i++) await Confirm("tok", "falsches-passwort");

        await Assert.That(await Confirm("tok", Right)).IsEqualTo(ConfirmEmailStatus.WrongPassword);
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.LockedOut)).IsEqualTo(1);
    }
}
