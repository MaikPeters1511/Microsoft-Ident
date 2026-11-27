using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace App.Api.Tests;

/// <summary>
/// Der Testserver hat keine echte Verbindung. Quelle und lokaler Anschluss kommen deshalb aus Test-Headern,
/// und zwar vor jeder Middleware der Anwendung.
/// </summary>
internal sealed class SimulatedConnection : IStartupFilter
{
    public const string RemoteHeader = "X-Test-Remote";
    public const string PortHeader = "X-Test-Port";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, following) =>
        {
            if (context.Request.Headers.TryGetValue(RemoteHeader, out var remote))
                context.Connection.RemoteIpAddress = IPAddress.Parse(remote.ToString());
            context.Connection.LocalPort = context.Request.Headers.TryGetValue(PortHeader, out var port)
                ? int.Parse(port.ToString()) : 8080;
            return following(context);
        });
        next(app);
    };

    public static void Add(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, SimulatedConnection>());
}
