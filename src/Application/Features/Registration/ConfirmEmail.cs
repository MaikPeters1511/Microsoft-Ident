using App.Application.Abstractions;
using App.Application.Features.Session;

namespace App.Application.Features.Registration;

public record ConfirmEmail(string? AccountId, string? Token, string? Password)
{
    public override string ToString() => nameof(ConfirmEmail); // keine Inhalte in Logs
}

/// <summary>WrongPassword gilt auch bei gesperrtem Konto.</summary>
public enum ConfirmEmailStatus { Confirmed, InvalidLink, WrongPassword }

public static class ConfirmEmailHandler
{
    // Der Link allein genügt nicht: Sonst könnte jemand ein Konto auf eine fremde Adresse anlegen,
    // und der Inhaber würde mit einem Klick das fremde Passwort freischalten.
    public static async Task<ConfirmEmailStatus> Handle(ConfirmEmail command,
        IAccountDirectory accounts, ICredentialService credentials, IMailOutbox outbox, AttemptSlot slot)
    {
        if (!AccountIdInput.IsPlausible(command.AccountId) || string.IsNullOrEmpty(command.Token)
            || await accounts.FindByIdAsync(command.AccountId!) is not { Confirmed: false } account
            || !await accounts.VerifyConfirmationTokenAsync(account, command.Token))
            return ConfirmEmailStatus.InvalidLink;

        var password = command.Password ?? "";
        if (password.Length is 0 or > 128
            || !await PasswordGate.PassesAsync(account, password, accounts, credentials, outbox, slot))
            return ConfirmEmailStatus.WrongPassword;

        return await accounts.ConfirmAsync(account.Id, command.Token)
            ? ConfirmEmailStatus.Confirmed
            : ConfirmEmailStatus.InvalidLink;
    }
}
