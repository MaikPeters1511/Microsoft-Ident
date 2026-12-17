namespace App.Application.Features.Mail;

public enum AccountMailKind { Confirmation, AlreadyRegistered, LockedOut, PasswordReset, PasswordChanged,
    TwoFactorEnabled, TwoFactorDisabled, RecoveryCodesRegenerated,
    PasskeyAdded, PasskeyRemoved,
    AdministratorGranted, AdministratorRevoked, AccountBlocked, AccountUnblocked, TwoFactorReset, InitialAdministratorGranted,
    // Neue Arten nur am Ende: Gespeicherte Nachrichten enthalten die Zahl.
    SignedOutEverywhere, DeletionRequested, DeletionCancelled, AccountDeleted }

/// <summary>Anmeldeverfahren ohne frei wählbare Texte: Passkey-Namen könnte auch ein Angreifer vergeben haben.</summary>
public record SignInFactors(IReadOnlyList<DateTimeOffset> PasskeysAdded, bool TwoFactor);

/// <summary>
/// Die Absicht einer Nachricht. Wird gespeichert: nie Passwörter, Codes, Tokens oder Links aufnehmen.
/// </summary>
public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? AccountId = null,
    SignInFactors? Factors = null, DateTimeOffset AcceptedAt = default, DateTimeOffset? DueAt = null)
{
    public override string ToString() => nameof(AccountMail); // keine Inhalte in Logs
}
