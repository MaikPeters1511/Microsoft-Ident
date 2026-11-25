namespace App.Application.Features.Mail;

public enum AccountMailKind { Confirmation, AlreadyRegistered }

public record AccountMail(AccountMailKind Kind, string To, string LanguageCode, string? Link);
