namespace App.Application.Features.Mail;

public static class MailTexts
{
    public static (string Subject, string Body) Render(AccountMail mail) => (mail.Kind, mail.LanguageCode) switch
    {
        (AccountMailKind.Confirmation, "en") => ("Confirm your account",
            $"Please confirm your account. The link is valid for 24 hours:\n\n{mail.Link}\n"),
        (AccountMailKind.Confirmation, _) => ("Bitte bestätige dein Konto",
            $"Bitte bestätige dein Konto. Der Link ist 24 Stunden gültig:\n\n{mail.Link}\n"),
        (AccountMailKind.AlreadyRegistered, "en") => ("Sign-up attempt with your address",
            "Someone tried to sign up with your address. You already have an account. Nothing was changed."),
        (AccountMailKind.AlreadyRegistered, _) => ("Registrierungsversuch mit deiner Adresse",
            "Jemand hat versucht, sich mit deiner Adresse zu registrieren. Du hast bereits ein Konto. Es wurde nichts geändert."),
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
        _ => throw new ArgumentOutOfRangeException(nameof(mail)),
    };
}
