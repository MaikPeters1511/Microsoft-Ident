using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Registration;

public record RegisterAccount(string? Email, string? Password, string? Language, string? Theme)
{
    public override string ToString() => nameof(RegisterAccount); // keine Inhalte in Logs
}

public record RegistrationAccepted;

/// <summary>Codes: "email.invalid", "password.tooShort", "password.invalid".</summary>
public record RegistrationRejected(IReadOnlyList<string> Errors);

public union RegisterAccountResult(RegistrationAccepted, RegistrationRejected);

public static class RegisterAccountHandler
{
    public static async Task<RegisterAccountResult> Handle(
        RegisterAccount command, IAccountDirectory accounts, IMailOutbox outbox, PublicUrl url, MailQuota quota)
    {
        var errors = new List<string>();
        if (!EmailAddress.TryCreate(command.Email, out var email)) errors.Add("email.invalid");
        var password = command.Password ?? "";
        errors.AddRange(await accounts.ValidatePasswordAsync(password));
        if (errors.Count > 0) return new RegistrationRejected(errors);

        var existing = await accounts.FindByEmailAsync(email);
        if (existing is null)
        {
            var theme = Enum.TryParse<Theme>(command.Theme, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t : Theme.System;
            var created = await accounts.TryCreateAsync(new(email, password, Language.From(command.Language), theme));
            if (created is not null)
            {
                if (quota.TryTake(AccountMailKind.Confirmation, created.Email))
                    await ConfirmationMail.QueueAsync(created, accounts, outbox, url);
                return new RegistrationAccepted();
            }
            existing = await accounts.FindByEmailAsync(email); // paralleles Anlegen
        }
        else accounts.SpendPasswordHashTime(password);

        if (existing is not null && quota.TryTake(AccountMailKind.AlreadyRegistered, existing.Email))
            await outbox.QueueAsync(new(AccountMailKind.AlreadyRegistered, existing.Email, existing.Language.Code, null));
        return new RegistrationAccepted();
    }
}
