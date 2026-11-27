using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace App.Api.Operations;

public static class TrustedProxy
{
    /// <summary>Angaben zu Adresse und Protokoll gelten nur, wenn sie vom konfigurierten Eingang kommen.</summary>
    public static IServiceCollection AddTrustedProxy(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["Proxy:Address"] is not { Length: > 0 } address) return services;
        return services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            // Ohne die Voreinstellungen: Auch localhost ist kein Eingang.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Add(IPAddress.Parse(address));
        });
    }
}
