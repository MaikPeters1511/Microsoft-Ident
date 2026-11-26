using App.Application.Features.Mail;
using App.Application.Features.Session;

namespace App.Application.Tests;

public class SignInTests
{
    private const string Right = "ein-langes-passwort";
    private readonly FakeAccounts _accounts = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly FakeUnknownSignIns _unknown;

    public SignInTests() => _unknown = new(_accounts);

    private Task<SignInOutcome> SignIn(string email, string password) =>
        SignInWithPasswordHandler.Handle(new(email, password), _accounts, _accounts, _outbox, _unknown, Slots.None);

    private static string Name(SignInOutcome outcome) => outcome switch
    {
        SignInAllowed => "allowed",
        SignInDenied => "denied",
        SecondFactorRequired => "second-factor",
    };

    [Test]
    public async Task ConfirmedAccount_WithRightPassword_IsAllowed()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await Assert.That(Name(await SignIn("a@example.test", Right))).IsEqualTo("allowed");
    }

    [Test]
    [Arguments("unbekannt@example.test")]
    [Arguments("keine-adresse")]
    [Arguments("a@example.test")]
    public async Task WrongCredentials_AreDenied_AndSpendHashTimeWithoutAccount(string email)
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await Assert.That(Name(await SignIn(email, "falsches-passwort"))).IsEqualTo("denied");
        await Assert.That(_accounts.HashSpent).IsEqualTo(email == "a@example.test" ? 0 : 1);
    }

    [Test]
    public async Task Unconfirmed_LooksLikeWrongCredentials_AndCountsFailures()
    {
        _accounts.Add("u@example.test", Right, confirmed: false);
        await Assert.That(Name(await SignIn("u@example.test", "falsches-passwort"))).IsEqualTo("denied");
        await Assert.That(_accounts.Failures("u@example.test")).IsEqualTo(1);
        await Assert.That(Name(await SignIn("u@example.test", Right))).IsEqualTo("denied");
    }

    [Test]
    public async Task FifthFailure_Locks_NotifiesOnce_AndBlocksRightPassword()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        for (var i = 0; i < 7; i++) await SignIn("a@example.test", "falsches-passwort");

        await Assert.That(Name(await SignIn("a@example.test", Right))).IsEqualTo("denied");
        await Assert.That(_outbox.Sent.Count(m => m.Kind == AccountMailKind.LockedOut)).IsEqualTo(1);
        await Assert.That(_accounts.Failures("a@example.test")).IsEqualTo(5);
    }

    [Test]
    public async Task SuccessfulSignIn_ResetsFailures()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        await SignIn("a@example.test", "falsches-passwort");
        await SignIn("a@example.test", Right);
        await Assert.That(_accounts.Failures("a@example.test")).IsEqualTo(0);
    }

    // Die Sitzung darf nur für den Stand entstehen, für den das Passwort geprüft wurde.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AllowedSignIn_CarriesTheStampThatWasVerified(bool twoFactor)
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        _accounts.SetTwoFactor("a@example.test", twoFactor);
        _accounts.SetStamp("a@example.test", "alt");
        _accounts.OnExclusive = () => _accounts.SetStamp("a@example.test", "geprueft");

        var stamp = await SignIn("a@example.test", Right) switch
        {
            SignInAllowed allowed => allowed.Stamp,
            SecondFactorRequired required => required.Stamp,
            SignInDenied => null,
        };

        await Assert.That(stamp).IsEqualTo("geprueft");
    }

    [Test]
    [Arguments("alt", false, true)]
    [Arguments("veraltet", false, false)]
    [Arguments("alt", true, false)]
    public async Task SecondFactor_OnlyCountsForTheStampOfThePendingSignIn(
        string pending, bool changesWhileVerifying, bool expected)
    {
        _accounts.Add("a@example.test", Right, confirmed: true);
        _accounts.SetTwoFactor("a@example.test", true);
        _accounts.SetStamp("a@example.test", "alt");
        var factor = new FakeSecondFactor(_accounts);
        if (changesWhileVerifying) factor.OnVerify = () => _accounts.SetStamp("a@example.test", "neu");

        var passed = await SignInWithSecondFactorHandler.Handle(
            new("a@example.test", pending, FakeSecondFactor.Code, false), _accounts, _accounts, factor, _outbox, Slots.None);

        await Assert.That(passed).IsEqualTo(expected);
        if (pending == "veraltet") await Assert.That(factor.CodeChecks).IsEqualTo(0);
    }

    // Wie bei einem vorhandenen Konto: fünf Prüfungen nacheinander, danach gesperrt und außerhalb der Sperre.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnknownAddress_IsCountedAndLockedLikeAnAccount(bool atOnce)
    {
        var count = atOnce ? 15 : 7;
        Task<SignInOutcome> Attempt(int _) => SignIn("niemand@example.test", "falsches-passwort");

        var outcomes = new List<SignInOutcome>();
        if (atOnce) outcomes.AddRange(await Task.WhenAll(Enumerable.Range(0, count).Select(Attempt)));
        else
            for (var i = 0; i < count; i++) outcomes.Add(await Attempt(i));

        await Assert.That(outcomes.All(o => o is SignInDenied)).IsTrue();
        await Assert.That(_unknown.HashesUnderLock).IsEqualTo(5);
        await Assert.That(_accounts.HashSpent).IsEqualTo(count);
        await Assert.That(_outbox.Sent).IsEmpty();
    }

    [Test]
    [Arguments("keine-adresse", false)]
    [Arguments("niemand@example.test", true)]
    public async Task InvalidInput_TouchesNoStore(string email, bool tooLong)
    {
        await SignIn(email, tooLong ? new string('x', 129) : "falsches-passwort");

        await Assert.That(_unknown.Accesses).IsEqualTo(0);
        await Assert.That(_accounts.HashSpent).IsEqualTo(1);
    }

    [Test]
    public async Task ExistingAccount_DoesNotUseTheStore()
    {
        _accounts.Add("a@example.test", Right, confirmed: true);

        await SignIn("a@example.test", "falsches-passwort");

        await Assert.That(_unknown.Accesses).IsEqualTo(0);
    }
}
