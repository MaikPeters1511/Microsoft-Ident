using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Registration;

/// <summary>Eine geprüfte Registrierung. Wird nur im Arbeitsspeicher gehalten.</summary>
public record CompleteRegistration(
    EmailAddress Email, string Password, Language Language, Theme Theme, ColorTheme ColorTheme)
{
    public override string ToString() => nameof(CompleteRegistration); // keine Inhalte in Logs
}

public static class CompleteRegistrationHandler
{
    public static async Task Handle(CompleteRegistration registration, IAccountDirectory accounts,
        IMailOutbox outbox, PublicUrl url, MailQuota quota)
    {
        var existing = await accounts.FindByEmailAsync(registration.Email);
        if (existing is null)
        {
            var created = await accounts.TryCreateAsync(
                new(registration.Email, registration.Password, registration.Language, registration.Theme,
                    registration.ColorTheme));
            if (created is not null)
            {
                if (quota.TryTake(AccountMailKind.Confirmation, created.Email))
                    await ConfirmationMail.QueueAsync(created, accounts, outbox, url);
                return;
            }
            existing = await accounts.FindByEmailAsync(registration.Email); // paralleles Anlegen
        }
        // Die Arbeit im Hintergrund soll in beiden Fällen ähnlich schwer sein.
        else accounts.SpendPasswordHashTime(registration.Password);

        if (existing is not null && quota.TryTake(AccountMailKind.AlreadyRegistered, existing.Email))
            await outbox.QueueAsync(new(AccountMailKind.AlreadyRegistered, existing.Email, existing.Language.Code, null));
    }
}
