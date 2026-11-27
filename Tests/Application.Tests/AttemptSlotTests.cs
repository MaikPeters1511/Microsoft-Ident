using System.Diagnostics;
using App.Application.Features.Session;

namespace App.Application.Tests;

// Echte Zeit mit weitem Abstand zwischen Fenster (200 ms) und Obergrenze; deshalb nicht neben anderen Tests.
[NotInParallel]
public class AttemptSlotTests
{
    private const string Right = "ein-langes-passwort";
    private const string Wrong = "falsches-passwort";
    private const string Known = "a@example.test";
    private const string Unknown = "niemand@example.test";

    // Zeitgeber dürfen wenige Millisekunden zu früh auslösen.
    private static readonly TimeSpan AtLeast = TimeSpan.FromMilliseconds(185);
    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(150);

    private readonly AttemptSlot _slot = new(TimeSpan.FromMilliseconds(200), TimeProvider.System);
    private readonly FakeAccounts _accounts = new();
    private readonly FakeUnknownSignIns _unknown;

    public AttemptSlotTests()
    {
        _unknown = new(_accounts);
        _accounts.Add(Known, Right, confirmed: true);
    }

    private Task<SignInOutcome> SignIn(string email, string password) => SignInWithPasswordHandler.Handle(
        new(email, password), _accounts, _accounts, new RecordingOutbox(), _unknown, _slot);

    private static async Task<TimeSpan> DurationOf(Func<Task> action)
    {
        var watch = Stopwatch.StartNew();
        await action();
        return watch.Elapsed;
    }

    [Test]
    public async Task Fill_WaitsForTheRestOfTheSlot_Only()
    {
        await Assert.That(await DurationOf(() => _slot.FillAsync(_slot.Start()))).IsGreaterThanOrEqualTo(AtLeast);

        var started = _slot.Start();
        await Task.Delay(250);
        await Assert.That(await DurationOf(() => _slot.FillAsync(started))).IsLessThan(Quick);
    }

    // Unter der Sperre: Nur so reihen sich gleichzeitige Versuche in gleich langen Schritten auf.
    [Test]
    public async Task CountedFailure_FillsTheSlotUnderTheLock_WithOrWithoutAccount()
    {
        await SignIn(Known, Wrong);
        await SignIn(Unknown, Wrong);

        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
        await Assert.That(_unknown.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }

    [Test]
    public async Task WrongSecondFactor_FillsTheSlotUnderTheLock()
    {
        _accounts.SetTwoFactor(Known, true);

        await SignInWithSecondFactorHandler.Handle(new(Known, "", "000000", false), _accounts, _accounts,
            new FakeSecondFactor(_accounts), new RecordingOutbox(), _slot);

        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }

    // Eine gelungene Prüfung muss gleich lang sein: Bei einem unbestätigten oder gesperrten Konto folgt trotzdem
    // eine Ablehnung, und eine kurze Dauer verriete dann das richtige Passwort.
    [Test]
    public async Task SuccessfulCheck_FillsTheSlotUnderTheLock()
    {
        await SignIn(Known, Right);

        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeniedSignIn_FillsTheSlot_WithRightAndWrongPassword(bool blocked)
    {
        const string other = "b@example.test";
        _accounts.Add(other, Right, confirmed: blocked);
        if (blocked) _accounts.SetBlocked(other);

        foreach (var password in new[] { Wrong, Right })
        {
            var denied = false;
            var duration = await DurationOf(async () => denied = await SignIn(other, password) is SignInDenied);

            await Assert.That(denied).IsTrue();
            await Assert.That(duration).IsGreaterThanOrEqualTo(AtLeast);
        }
    }

    [Test]
    public async Task CorrectSecondFactor_FillsTheSlotUnderTheLock()
    {
        _accounts.SetTwoFactor(Known, true);

        var signedIn = await SignInWithSecondFactorHandler.Handle(new(Known, "", FakeSecondFactor.Code, false),
            _accounts, _accounts, new FakeSecondFactor(_accounts), new RecordingOutbox(), _slot);

        await Assert.That(signedIn).IsTrue();
        await Assert.That(_accounts.TimeUnderLock).IsGreaterThanOrEqualTo(AtLeast);
    }

    // Gesperrt wird nicht gezählt; diese Versuche waren schon vorher nicht unterscheidbar.
    [Test]
    public async Task LockedAttempts_DoNotWait()
    {
        for (var i = 0; i < 5; i++)
        {
            await SignIn(Known, Wrong);
            await SignIn(Unknown, Wrong);
        }

        await SignIn(Known, Wrong);
        await SignIn(Unknown, Wrong);

        await Assert.That(_accounts.TimeUnderLock).IsLessThan(Quick);
        await Assert.That(_unknown.TimeUnderLock).IsLessThan(Quick);
    }
}
