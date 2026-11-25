using App.Application.Abstractions;

namespace App.Application.Features.Registration;

public record ConfirmEmail(string? AccountId, string? Token);

public static class ConfirmEmailHandler
{
    public static Task<bool> Handle(ConfirmEmail command, IAccountDirectory accounts) =>
        string.IsNullOrEmpty(command.AccountId) || string.IsNullOrEmpty(command.Token)
            ? Task.FromResult(false)
            : accounts.ConfirmAsync(command.AccountId, command.Token);
}
