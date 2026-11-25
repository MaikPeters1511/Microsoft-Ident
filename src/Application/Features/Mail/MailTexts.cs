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
        _ => throw new ArgumentOutOfRangeException(nameof(mail)),
    };
}
