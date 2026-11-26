using System.Threading.RateLimiting;

namespace App.Api.Security;

// Hinter dem Dev-Proxy ist die Quelle immer localhost. Produktiv sind ForwardedHeaders
// mit KnownProxies nötig, sonst teilen sich alle Besucher ein Limit.
public static class AuthRateLimit
{
    /// <summary>Anonyme Anmeldefunktionen: 20 Anfragen pro Minute und Quelle.</summary>
    public const string Policy = "auth";

    /// <summary>
    /// Token-Abruf: eigenes, höheres Limit. Die SPA ruft vor jedem POST ein Token ab, auch angemeldet.
    /// </summary>
    public const string TokenPolicy = "antiforgery";

    private const int TokenFactor = 5;
    private const int DefaultLimit = 20;

    /// <summary>Ein höheres Limit ist nur für Tests und Entwicklung gedacht.</summary>
    public static void EnsureNotRaised(IConfiguration configuration)
    {
        if (configuration.GetValue("RateLimit:PermitLimit", DefaultLimit) > DefaultLimit)
            throw new InvalidOperationException("RateLimit:PermitLimit darf außerhalb von Development höchstens 20 sein.");
    }

    public static IServiceCollection AddAuthRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Policy, context => PerSource(context, factor: 1));
            options.AddPolicy(TokenPolicy, context => PerSource(context, TokenFactor));
        });

    private static RateLimitPartition<string> PerSource(HttpContext context, int factor)
    {
        var limit = context.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimit:PermitLimit", DefaultLimit) * factor;
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
    }
}
