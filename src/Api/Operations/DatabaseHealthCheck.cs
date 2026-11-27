using App.Infrastructure.Identity;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace App.Api.Operations;

/// <summary>Bereit ist die API nur, wenn sie ihre Datenbank erreicht. Die Antwort nennt keine Einzelheiten.</summary>
public sealed class DatabaseHealthCheck(AppDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await database.Database.CanConnectAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
}
