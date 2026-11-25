using App.Application.Abstractions;

namespace App.Application.Features.Profile;

public record GetProfile(string AccountId);

public static class GetProfileHandler
{
    public static Task<App.Application.Abstractions.Profile> Handle(GetProfile query, IProfileStore profiles) =>
        profiles.GetAsync(query.AccountId);
}
