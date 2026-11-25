namespace App.Application.Features.Mail;

public enum AccountMailKind { Confirmation, AlreadyRegistered, LockedOut, PasswordReset, PasswordChanged,
    TwoFactorEnabled, TwoFactorDisabled, RecoveryCodesRegenerated,
    PasskeyAdded, PasskeyRemoved,
    AdministratorGranted, AdministratorRevoked, AccountBlocked, AccountUnblocked, TwoFactorReset }

public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? Link)
{
    public override string ToString() => nameof(AccountMail); // keine Inhalte in Logs
}
