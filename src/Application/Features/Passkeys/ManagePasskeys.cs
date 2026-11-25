using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Passkeys;

public record ListPasskeys(string AccountId)
{
    public override string ToString() => nameof(ListPasskeys); // keine Inhalte in Logs
}

public static class ListPasskeysHandler
{
    public static Task<IReadOnlyList<PasskeyInfo>> Handle(ListPasskeys query, IPasskeyService passkeys) =>
        passkeys.ListAsync(query.AccountId);
}

public record RenamePasskey(string AccountId, string? PasskeyId, string? Name)
{
    public override string ToString() => nameof(RenamePasskey); // keine Inhalte in Logs
}

public enum RenameStatus { Renamed, InvalidName, NotFound }

public static class RenamePasskeyHandler
{
    public static async Task<RenameStatus> Handle(RenamePasskey command, IPasskeyService passkeys)
    {
        if (!PasskeyName.TryCreate(command.Name, out var name)) return RenameStatus.InvalidName;
        return !string.IsNullOrEmpty(command.PasskeyId)
            && await passkeys.RenameAsync(command.AccountId, command.PasskeyId, name)
                ? RenameStatus.Renamed
                : RenameStatus.NotFound;
    }
}

public record RemovePasskey(string AccountId, string? PasskeyId)
{
    public override string ToString() => nameof(RemovePasskey); // keine Inhalte in Logs
}

public static class RemovePasskeyHandler
{
    public static async Task<bool> Handle(RemovePasskey command, IAccountDirectory accounts,
        IPasskeyService passkeys, IMailOutbox outbox)
    {
        if (string.IsNullOrEmpty(command.PasskeyId)
            || await accounts.FindByIdAsync(command.AccountId) is not { } account
            || !await passkeys.RemoveAsync(account.Id, command.PasskeyId))
            return false;
        await outbox.QueueAsync(new(AccountMailKind.PasskeyRemoved, account.Email, account.Language.Code, null));
        return true;
    }
}
