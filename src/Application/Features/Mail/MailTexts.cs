using System.Globalization;

namespace App.Application.Features.Mail;

public static class MailTexts
{
    private static string Dates(SignInFactors factors) => factors.PasskeysAdded.Count == 0 ? "–" : string.Join(", ",
        factors.PasskeysAdded.Order().Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    private static string GermanFactors(SignInFactors? factors, string withoutOwn) => factors is null ? "" :
        $"\n\nAnmeldeverfahren deines Kontos:\nPasskeys: {factors.PasskeysAdded.Count} (hinzugefügt am {Dates(factors)})\n2FA per Authenticator-App: {(factors.TwoFactor ? "aktiv" : "nicht aktiv")}\n\nDu wurdest abgemeldet. Prüfe nach der Anmeldung diese Verfahren. Kennst du eines nicht und hast du ein eigenes: Melde dich mit dem eigenen an, entferne das fremde und ändere dein Passwort. {withoutOwn}";

    private static string EnglishFactors(SignInFactors? factors, string withoutOwn) => factors is null ? "" :
        $"\n\nSign-in methods of your account:\nPasskeys: {factors.PasskeysAdded.Count} (added on {Dates(factors)})\n2FA with an authenticator app: {(factors.TwoFactor ? "on" : "off")}\n\nYou have been signed out. After signing in, check these methods. If you do not recognize one and have one of your own: sign in with yours, remove the other one and change your password. {withoutOwn}";

    // Ohne eigenes Verfahren verlangt jede Änderung eine starke Anmeldung, die nur das fremde ermöglicht.
    private const string AskAdministratorDe =
        "Hast du kein eigenes, kannst du das fremde nicht selbst entfernen. Wende dich sofort an eine andere Person mit Administratorrolle, damit sie dein Konto sperrt oder dir die Rolle entzieht.";
    private const string AskAdministratorEn =
        "If you have none of your own, you cannot remove the other one yourself. Immediately ask another administrator to block your account or remove your role.";
    private const string AskOperatorDe =
        "Hast du kein eigenes, kannst du das nicht selbst beheben. Wende dich sofort an den Betrieb der Anwendung.";
    private const string AskOperatorEn =
        "If you have none of your own, you cannot fix this yourself. Contact the operator of the application immediately.";

    public static (string Subject, string Body) Render(AccountMail mail, string? link = null) => (mail.Kind, mail.LanguageCode) switch
    {
        (AccountMailKind.Confirmation, "en") => ("Confirm your account",
            $"Please confirm your account. You need the password you chose when signing up. The link is valid for 24 hours:\n\n{link}\n\nIf you did not sign up, ignore this message, or take over the address with \"Forgot your password?\".\n"),
        (AccountMailKind.Confirmation, _) => ("Bitte bestätige dein Konto",
            $"Bitte bestätige dein Konto. Dafür brauchst du das Passwort deiner Registrierung. Der Link ist 24 Stunden gültig:\n\n{link}\n\nHast du dich nicht registriert, ignoriere diese Nachricht oder übernimm die Adresse über „Passwort vergessen“.\n"),
        (AccountMailKind.AlreadyRegistered, "en") => ("Sign-up attempt with your address",
            "Someone tried to sign up with your address. An account already exists, and nothing was changed. If you did not create it, use \"Forgot your password?\"."),
        (AccountMailKind.AlreadyRegistered, _) => ("Registrierungsversuch mit deiner Adresse",
            "Jemand hat versucht, sich mit deiner Adresse zu registrieren. Es gibt bereits ein Konto, geändert wurde nichts. Hast du es nicht selbst angelegt, nutze „Passwort vergessen“."),
        (AccountMailKind.LockedOut, "en") => ("Your account is temporarily locked",
            "After several failed attempts, password sign-in is locked for 15 minutes. If this was not you, reset your password."),
        (AccountMailKind.LockedOut, _) => ("Dein Konto ist vorübergehend gesperrt",
            "Nach mehreren Fehlversuchen ist die Anmeldung mit Passwort 15 Minuten gesperrt. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.PasswordReset, "en") => ("Reset your password",
            $"Use this link to set a new password. It is valid for 1 hour and works only once:\n\n{link}\n\nIf you did not request this, ignore this message."),
        (AccountMailKind.PasswordReset, _) => ("Passwort zurücksetzen",
            $"Über diesen Link vergibst du ein neues Passwort. Er ist 1 Stunde gültig und nur einmal verwendbar:\n\n{link}\n\nHast du das nicht angefordert, ignoriere diese Nachricht."),
        (AccountMailKind.PasswordChanged, "en") => ("Your password was changed",
            "Your password was changed. After signing in, check your passkeys. If this was not you, reset your password again."),
        (AccountMailKind.PasswordChanged, _) => ("Dein Passwort wurde geändert",
            "Dein Passwort wurde geändert. Prüfe nach der Anmeldung deine Passkeys. Warst du das nicht, setze dein Passwort erneut zurück."),
        (AccountMailKind.TwoFactorEnabled, "en") => ("Two-factor authentication enabled",
            "Two-factor authentication was enabled for your account. If this was not you, reset your password."),
        (AccountMailKind.TwoFactorEnabled, _) => ("Zwei-Faktor-Authentifizierung aktiviert",
            "Für dein Konto wurde die Zwei-Faktor-Authentifizierung aktiviert. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.TwoFactorDisabled, "en") => ("Two-factor authentication disabled",
            "Two-factor authentication was disabled for your account. If this was not you, reset your password."),
        (AccountMailKind.TwoFactorDisabled, _) => ("Zwei-Faktor-Authentifizierung deaktiviert",
            "Für dein Konto wurde die Zwei-Faktor-Authentifizierung deaktiviert. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.RecoveryCodesRegenerated, "en") => ("New recovery codes",
            "New recovery codes were created. The old ones no longer work. If this was not you, reset your password."),
        (AccountMailKind.RecoveryCodesRegenerated, _) => ("Neue Wiederherstellungscodes",
            "Es wurden neue Wiederherstellungscodes erzeugt. Die alten gelten nicht mehr. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.PasskeyAdded, "en") => ("New passkey",
            "A passkey was added to your account. If this was not you, remove it and reset your password."),
        (AccountMailKind.PasskeyAdded, _) => ("Neuer Passkey",
            "Deinem Konto wurde ein Passkey hinzugefügt. Warst du das nicht, entferne den Passkey und setze dein Passwort zurück."),
        (AccountMailKind.PasskeyRemoved, "en") => ("Passkey removed",
            "A passkey was removed from your account. If this was not you, reset your password."),
        (AccountMailKind.PasskeyRemoved, _) => ("Passkey entfernt",
            "Von deinem Konto wurde ein Passkey entfernt. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.AdministratorGranted, "en") => ("You are now an administrator",
            "Your account was given the administrator role. To use the administration, sign in with a passkey or with two-factor authentication. If you did not expect this, contact another administrator." + EnglishFactors(mail.Factors, AskAdministratorEn)),
        (AccountMailKind.AdministratorGranted, _) => ("Du bist jetzt Administrator",
            "Deinem Konto wurde die Rolle Administrator gegeben. Für die Administration meldest du dich mit Passkey oder mit Zwei-Faktor-Authentifizierung an. Hast du das nicht erwartet, wende dich an eine andere Person mit Administratorrolle." + GermanFactors(mail.Factors, AskAdministratorDe)),
        (AccountMailKind.InitialAdministratorGranted, "en") => ("You are the first administrator",
            "The application gave your account the administrator role when it started. To use the administration, sign in with a passkey or with two-factor authentication." + EnglishFactors(mail.Factors, AskOperatorEn)),
        (AccountMailKind.InitialAdministratorGranted, _) => ("Du bist der erste Administrator",
            "Die Anwendung hat deinem Konto beim Start die Rolle Administrator gegeben. Für die Administration meldest du dich mit Passkey oder mit Zwei-Faktor-Authentifizierung an." + GermanFactors(mail.Factors, AskOperatorDe)),
        (AccountMailKind.AdministratorRevoked, "en") => ("Administrator role removed",
            "The administrator role was removed from your account."),
        (AccountMailKind.AdministratorRevoked, _) => ("Administratorrolle entzogen",
            "Deinem Konto wurde die Rolle Administrator entzogen."),
        (AccountMailKind.AccountBlocked, "en") => ("Your account was blocked",
            "An administrator blocked your account. You cannot sign in until it is unblocked."),
        (AccountMailKind.AccountBlocked, _) => ("Dein Konto wurde gesperrt",
            "Dein Konto wurde durch die Administration gesperrt. Bis zur Entsperrung kannst du dich nicht anmelden."),
        (AccountMailKind.AccountUnblocked, "en") => ("Your account was unblocked",
            "An administrator unblocked your account. You can sign in again."),
        (AccountMailKind.AccountUnblocked, _) => ("Dein Konto wurde entsperrt",
            "Dein Konto wurde durch die Administration entsperrt. Du kannst dich wieder anmelden."),
        (AccountMailKind.TwoFactorReset, "en") => ("Two-factor authentication was reset",
            "An administrator reset two-factor authentication for your account. Set it up again after signing in. If you did not ask for this, reset your password."),
        (AccountMailKind.TwoFactorReset, _) => ("Zwei-Faktor-Authentifizierung zurückgesetzt",
            "Die Zwei-Faktor-Authentifizierung deines Kontos wurde durch die Administration zurückgesetzt. Richte sie nach der Anmeldung neu ein. Hast du das nicht veranlasst, setze dein Passwort zurück."),
        (AccountMailKind.SignedOutEverywhere, "en") => ("You were signed out everywhere",
            "All sessions of your account were ended, on every device. If this was not you, reset your password with \"Forgot your password?\" and check your passkeys and two-factor authentication."),
        (AccountMailKind.SignedOutEverywhere, _) => ("Du wurdest überall abgemeldet",
            "Alle Sitzungen deines Kontos wurden beendet, auf jedem Gerät. Warst du das nicht, setze dein Passwort über „Passwort vergessen“ zurück und prüfe deine Passkeys und die Zwei-Faktor-Authentifizierung."),
        (AccountMailKind.DeletionRequested, "en") => ("Your account will be deleted",
            $"You asked to delete your account. It will be deleted on {Due(mail)}, and you cannot sign in until then. If you do not want this, cancel the deletion until then with this link and your password:\n\n{link}\n\nIf you did not ask for this, cancel it right away and reset your password with \"Forgot your password?\"."),
        (AccountMailKind.DeletionRequested, _) => ("Dein Konto wird gelöscht",
            $"Du hast beantragt, dein Konto zu löschen. Es wird am {Due(mail)} gelöscht, bis dahin kannst du dich nicht anmelden. Möchtest du das nicht, widerrufe die Löschung bis dahin mit diesem Link und deinem Passwort:\n\n{link}\n\nHast du das nicht beantragt, widerrufe sie sofort und setze dein Passwort über „Passwort vergessen“ zurück."),
        (AccountMailKind.DeletionCancelled, "en") => ("Account deletion cancelled",
            "The deletion of your account was cancelled. You can sign in again. If this was not you, change your password and check your passkeys and two-factor authentication."),
        (AccountMailKind.DeletionCancelled, _) => ("Löschung deines Kontos widerrufen",
            "Die Löschung deines Kontos wurde widerrufen. Du kannst dich wieder anmelden. Warst du das nicht, ändere dein Passwort und prüfe deine Passkeys und die Zwei-Faktor-Authentifizierung."),
        (AccountMailKind.AccountDeleted, "en") => ("Your account was deleted",
            "Your account was deleted, together with its data. Copies in backups disappear when the backups expire."),
        (AccountMailKind.AccountDeleted, _) => ("Dein Konto wurde gelöscht",
            "Dein Konto wurde samt seinen Daten gelöscht. Kopien in Sicherungen verschwinden, wenn die Sicherungen ablaufen."),
        _ => throw new ArgumentOutOfRangeException(nameof(mail)),
    };

    private static string Due(AccountMail mail) =>
        mail.DueAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "–";
}
