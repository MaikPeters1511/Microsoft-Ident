using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Application.Features.Profile;

public record UpdateDisplayName(string AccountId, string? DisplayName)
{
    public override string ToString() => nameof(UpdateDisplayName); // keine Inhalte in Logs
}

public static class UpdateDisplayNameHandler
{
    public static async Task<bool> Handle(UpdateDisplayName command, IProfileStore profiles)
    {
        if (!DisplayName.TryCreate(command.DisplayName, out var name)) return false;
        await profiles.SetDisplayNameAsync(command.AccountId, name);
        return true;
    }
}
