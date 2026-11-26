using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Passkeys;
using App.Application.Features.TwoFactor;

namespace App.Application.Tests;

public class PasskeyTests
{
    private const string Id = "a@example.test";
    private readonly FakeAccounts _accounts = new();
    private readonly FakePasskeys _passkeys = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly FakeAdministration _store = new();

    public PasskeyTests()
    {
        _accounts.Add(Id, "ein-langes-passwort", confirmed: true);
        _store.Add(Id, a => a.Passkeys = 0);
        _passkeys.OnChanged = () => _store.Accounts[Id].Passkeys = _passkeys.Names.Count;
    }

    private Task<RemovePasskeyStatus> Remove(string id) =>
        RemovePasskeyHandler.Handle(new(Id, id), _accounts, _accounts, _store, _passkeys, _outbox);

    private string AsAdministratorWithOnePasskey(bool twoFactor = false)
    {
        _passkeys.Seed("Einziger");
        var account = _store.Accounts[Id];
        (account.IsAdministrator, account.Passkeys, account.TwoFactor) = (true, 1, twoFactor);
        return _passkeys.IdOf("Einziger");
    }

    private Task<RegisterPasskeyStatus> Register(string? json = "gueltig") =>
        RegisterPasskeyHandler.Handle(new(Id, json), _accounts, _accounts, _passkeys, _outbox);

    [Test]
    public async Task Registration_StoresUnderADefaultName_AndNotifies()
    {
        await Assert.That(await Register()).IsEqualTo(RegisterPasskeyStatus.Added);
        await Assert.That(_passkeys.Names).IsEquivalentTo(["Passkey 1"]);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.PasskeyAdded);
    }

    [Test]
    public async Task DefaultName_UsesTheFirstFreeNumber()
    {
        _passkeys.Seed("Passkey 1", "Passkey 3");
        await Register();
        await Assert.That(_passkeys.Names).Contains("Passkey 2");
    }

    [Test]
    public async Task EleventhPasskey_IsRefused_WithoutVerification()
    {
        _passkeys.Seed(Enumerable.Range(1, 10).Select(i => $"P{i}").ToArray());

        await Assert.That(await Register()).IsEqualTo(RegisterPasskeyStatus.LimitReached);
        await Assert.That(_passkeys.Verifications).IsEqualTo(0);
        await Assert.That(await CreatePasskeyOptionsHandler.Handle(new(Id), _passkeys)).IsNull();
    }

    [Test]
    public async Task ParallelRegistrations_CannotExceedTheLimit()
    {
        _passkeys.Seed(Enumerable.Range(1, 9).Select(i => $"P{i}").ToArray());

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Register()));

        await Assert.That(results.Count(r => r == RegisterPasskeyStatus.Added)).IsEqualTo(1);
        await Assert.That(_passkeys.Names.Count).IsEqualTo(10);
    }

    [Test]
    [Arguments(null, 0)]
    [Arguments("", 0)]
    [Arguments("ungueltig", 1)]
    public async Task InvalidResponse_StoresNothing(string? json, int verifications)
    {
        await Assert.That(await Register(json)).IsEqualTo(RegisterPasskeyStatus.Invalid);
        await Assert.That(_passkeys.Names).IsEmpty();
        await Assert.That(_passkeys.Verifications).IsEqualTo(verifications);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task OverlongInput_IsNeverVerified()
    {
        await Register(new string('x', 32_769));
        await SignInWithPasskeyHandler.Handle(new(new string('x', 32_769)), _accounts, _passkeys);

        await Assert.That(_passkeys.Verifications).IsEqualTo(0);
    }

    [Test]
    public async Task SignIn_RequiresAConfirmedAccount()
    {
        _passkeys.AssertionAccount = Id;
        await Assert.That(await SignInWithPasskeyHandler.Handle(new("gueltig"), _accounts, _passkeys))
            .IsEqualTo(new VerifiedSignIn(Id, "geprueft"));

        _accounts.Add(Id, "ein-langes-passwort", confirmed: false);
        await Assert.That(await SignInWithPasskeyHandler.Handle(new("gueltig"), _accounts, _passkeys)).IsNull();
    }

    // Die automatische Sperre entsteht durch fremde Fehlversuche und darf Passkeys nicht blockieren.
    [Test]
    public async Task SignIn_WorksWhileAutomaticallyLocked()
    {
        var account = (await _accounts.FindByIdAsync(Id))!;
        for (var i = 0; i < 5; i++) await _accounts.RegisterFailureAsync(account);
        _passkeys.AssertionAccount = Id;

        await Assert.That(await SignInWithPasskeyHandler.Handle(new("gueltig"), _accounts, _passkeys))
            .IsEqualTo(new VerifiedSignIn(Id, "geprueft"));
    }

    [Test]
    public async Task Rename_RejectsInvalidNames_AndUnknownPasskeys()
    {
        _passkeys.Seed("Alt");
        var id = _passkeys.IdOf("Alt");

        await Assert.That(await RenamePasskeyHandler.Handle(new(Id, id, ""), _passkeys))
            .IsEqualTo(RenameStatus.InvalidName);
        await Assert.That(_passkeys.Names).IsEquivalentTo(["Alt"]);
        await Assert.That(await RenamePasskeyHandler.Handle(new(Id, "fremd", "Neu"), _passkeys))
            .IsEqualTo(RenameStatus.NotFound);
        await Assert.That(await RenamePasskeyHandler.Handle(new(Id, id, "Neu"), _passkeys))
            .IsEqualTo(RenameStatus.Renamed);
    }

    [Test]
    public async Task LastPasskey_CanBeRemoved_AndNotifiesOnce()
    {
        _passkeys.Seed("Einziger");
        var id = _passkeys.IdOf("Einziger");

        await Assert.That(await Remove(id)).IsEqualTo(RemovePasskeyStatus.Removed);
        await Assert.That(await Remove(id)).IsEqualTo(RemovePasskeyStatus.NotFound);
        await Assert.That(_outbox.Sent.Single().Kind).IsEqualTo(AccountMailKind.PasskeyRemoved);
    }

    [Test]
    public async Task Administrator_KeepsTheLastFactor()
    {
        var id = AsAdministratorWithOnePasskey();

        await Assert.That(await Remove(id)).IsEqualTo(RemovePasskeyStatus.LastFactor);

        await Assert.That(_passkeys.Names).IsEquivalentTo(["Einziger"]);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    public async Task Administrator_WithTwoFactor_MayRemoveThePasskey() =>
        await Assert.That(await Remove(AsAdministratorWithOnePasskey(twoFactor: true)))
            .IsEqualTo(RemovePasskeyStatus.Removed);

    [Test]
    public async Task UnknownPasskey_IsNotFound_NotRefusedAsLastFactor()
    {
        AsAdministratorWithOnePasskey();

        await Assert.That(await Remove("fremd")).IsEqualTo(RemovePasskeyStatus.NotFound);
    }

    [Test]
    public async Task RemovingBothFactorsAtOnce_LeavesOne()
    {
        var id = AsAdministratorWithOnePasskey(twoFactor: true);
        _accounts.SetTwoFactor(Id, true);
        var factor = new FakeSecondFactor(_accounts) { OnChanged = () => _store.Accounts[Id].TwoFactor = false };

        _store.ExpectConcurrentReads();

        var passkey = Remove(id);
        var twoFactor = DisableTwoFactorHandler.Handle(new(Id), _accounts, _accounts, _store, factor, _outbox);
        await Task.WhenAll(passkey, twoFactor);

        var refused = new[]
        {
            await passkey == RemovePasskeyStatus.LastFactor, await twoFactor == DisableTwoFactorStatus.LastFactor,
        };
        await Assert.That(refused.Count(r => r)).IsEqualTo(1);
        await Assert.That(_store.Accounts[Id].TwoFactor || _store.Accounts[Id].Passkeys > 0).IsTrue();
    }
}
