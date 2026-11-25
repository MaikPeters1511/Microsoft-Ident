namespace App.Application.Features.Mail;

public static class MailTexts
{
    public static (string Subject, string Body) Render(AccountMail mail) => (mail.Kind, mail.LanguageCode) switch
    {
        (AccountMailKind.Confirmation, "en") => ("Confirm your account",
            $"Please confirm your account. You need the password you chose when signing up. The link is valid for 24 hours:\n\n{mail.Link}\n\nIf you did not sign up, ignore this message, or take over the address with \"Forgot your password?\".\n"),
        (AccountMailKind.Confirmation, _) => ("Bitte bestätige dein Konto",
            $"Bitte bestätige dein Konto. Dafür brauchst du das Passwort deiner Registrierung. Der Link ist 24 Stunden gültig:\n\n{mail.Link}\n\nHast du dich nicht registriert, ignoriere diese Nachricht oder übernimm die Adresse über „Passwort vergessen“.\n"),
        (AccountMailKind.AlreadyRegistered, "en") => ("Sign-up attempt with your address",
            "Someone tried to sign up with your address. An account already exists, and nothing was changed. If you did not create it, use \"Forgot your password?\"."),
        (AccountMailKind.AlreadyRegistered, _) => ("Registrierungsversuch mit deiner Adresse",
            "Jemand hat versucht, sich mit deiner Adresse zu registrieren. Es gibt bereits ein Konto, geändert wurde nichts. Hast du es nicht selbst angelegt, nutze „Passwort vergessen“."),
        (AccountMailKind.LockedOut, "en") => ("Your account is temporarily locked",
            "After several failed attempts, password sign-in is locked for 15 minutes. If this was not you, reset your password."),
        (AccountMailKind.LockedOut, _) => ("Dein Konto ist vorübergehend gesperrt",
            "Nach mehreren Fehlversuchen ist die Anmeldung mit Passwort 15 Minuten gesperrt. Warst du das nicht, setze dein Passwort zurück."),
        (AccountMailKind.PasswordReset, "en") => ("Reset your password",
            $"Use this link to set a new password. It is valid for 1 hour and works only once:\n\n{mail.Link}\n\nIf you did not request this, ignore this message."),
        (AccountMailKind.PasswordReset, _) => ("Passwort zurücksetzen",
            $"Über diesen Link vergibst du ein neues Passwort. Er ist 1 Stunde gültig und nur einmal verwendbar:\n\n{mail.Link}\n\nHast du das nicht angefordert, ignoriere diese Nachricht."),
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
        _ => throw new ArgumentOutOfRangeException(nameof(mail)),
    };
}
