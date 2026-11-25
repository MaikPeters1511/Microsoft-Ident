using App.Application.Abstractions;
using App.Domain.Accounts;

namespace App.Api.Security;

public sealed class RecentAuthenticationFilter(ISessionService session, TimeProvider time) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        await session.CurrentAsync() is { } current
        && RecentAuthentication.IsRecent(current.AuthenticatedAt, time.GetUtcNow())
            ? await next(context)
            : Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = "auth.reauthentication_required" });
}
