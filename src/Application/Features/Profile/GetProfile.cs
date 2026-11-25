using App.Application.Abstractions;

namespace App.Application.Features.Profile;

public record GetProfile(string AccountId)
{
    public override string ToString() => nameof(GetProfile); // keine Inhalte in Logs
}

public static class GetProfileHandler
{
    public static Task<App.Application.Abstractions.Profile> Handle(GetProfile query, IProfileStore profiles) =>
        profiles.GetAsync(query.AccountId);
}
