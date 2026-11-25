namespace App.Application.Features.Mail;

public enum AccountMailKind { Confirmation, AlreadyRegistered, LockedOut, PasswordReset, PasswordChanged }

public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? Link);
