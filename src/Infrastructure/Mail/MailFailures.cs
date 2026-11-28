using MailKit.Net.Smtp;

namespace App.Infrastructure.Mail;

public static class MailFailures
{
    /// <summary>Nur die Ablehnung der Nachricht oder ihres Empfängers (5xx) ist endgültig.</summary>
    public static bool IsRejection(Exception e) => e is SmtpCommandException
    {
        ErrorCode: SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.MessageNotAccepted
    } command && (int)command.StatusCode >= 500;
}
