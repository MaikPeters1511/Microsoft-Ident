using App.Application.Abstractions;

namespace App.Application.Features.TwoFactor;

public record GetTwoFactorStatus(string AccountId)
{
    public override string ToString() => nameof(GetTwoFactorStatus); // keine Inhalte in Logs
}

public static class GetTwoFactorStatusHandler
{
    public static Task<TwoFactorStatus> Handle(GetTwoFactorStatus query, ISecondFactorService factor) =>
        factor.StatusAsync(query.AccountId);
}
