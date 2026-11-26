namespace App.Application.Features.Mail;

public enum AccountMailKind { Confirmation, AlreadyRegistered, LockedOut, PasswordReset, PasswordChanged,
    TwoFactorEnabled, TwoFactorDisabled, RecoveryCodesRegenerated,
    PasskeyAdded, PasskeyRemoved,
    AdministratorGranted, AdministratorRevoked, AccountBlocked, AccountUnblocked, TwoFactorReset, InitialAdministratorGranted }

/// <summary>Anmeldeverfahren ohne frei wählbare Texte: Passkey-Namen könnte auch ein Angreifer vergeben haben.</summary>
public record SignInFactors(IReadOnlyList<DateTimeOffset> PasskeysAdded, bool TwoFactor);

public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? Link, SignInFactors? Factors = null)
{
    public override string ToString() => nameof(AccountMail); // keine Inhalte in Logs
}
