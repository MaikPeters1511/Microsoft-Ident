using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace App.Api.Operations;

public static class HealthPort
{
    /// <summary>
    /// Gesundheitsprüfungen im Betrieb auf einem eigenen Anschluss, den der Eingang nicht weiterleitet. Entschieden
    /// wird nach dem Anschluss, nicht nach dem Host-Header, den der Aufrufer bestimmt.
    /// </summary>
    public static IApplicationBuilder UseHealthPort(this IApplicationBuilder app, IConfiguration configuration)
    {
        if (configuration.GetValue<int?>("Health:Port") is not { } port) return app;
        return app.MapWhen(context => context.Connection.LocalPort == port, branch =>
        {
            branch.UseHealthChecks("/alive", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
            branch.UseHealthChecks("/health");
            branch.Run(context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        });
    }
}
