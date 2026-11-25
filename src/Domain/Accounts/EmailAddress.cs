using System.Net.Mail;

namespace App.Domain.Accounts;

public readonly record struct EmailAddress
{
    public string Value { get; }
    private EmailAddress(string value) => Value = value;

    public static bool TryCreate(string? input, out EmailAddress email)
    {
        email = default;
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 254 || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || !MailAddress.TryCreate(text, out var parsed) || parsed.Address != text)
            return false;
        email = new EmailAddress(text);
        return true;
    }
}
