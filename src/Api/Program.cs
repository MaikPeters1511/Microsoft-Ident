using System.Net.Sockets;
using App.Api;
using App.Api.Endpoints;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Registration;
using App.Infrastructure;
using App.Infrastructure.Identity;
using JasperFx.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Wolverine;
using Wolverine.ErrorHandling;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddSpaAntiforgery();
builder.Services.AddAuthRateLimit();
builder.AddInfrastructure();
builder.Services.AddScoped<IMailOutbox, WolverineMailOutbox>();
builder.Services.AddSingleton(new PublicUrl(new Uri(builder.Configuration["App:PublicUrl"]
    ?? throw new InvalidOperationException("App:PublicUrl ist nicht konfiguriert."))));
builder.Host.UseWolverine(options =>
{
    options.Discovery.IncludeAssembly(typeof(RegisterAccount).Assembly);
    // UserManager braucht IServiceProvider, und AddDbContext registriert eine Factory.
    // Gezielte Ausnahme statt die ServiceLocationPolicy global zu lockern.
    options.CodeGeneration.AlwaysUseServiceLocationFor<IAccountDirectory>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<ICredentialService>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<ISecondFactorService>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IProfileStore>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IPasskeyService>();
    // Mailserver kurzzeitig nicht erreichbar: erneut versuchen.
    options.Policies.OnException<SocketException>().RetryWithCooldown(1.Seconds(), 5.Seconds(), 15.Seconds());
});
builder.Services.AddAccountSessions(builder.Configuration);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseRateLimiter();
app.UseApiAntiforgery();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.MapAntiforgeryToken();
app.MapRegistration();
app.MapSession();
app.MapRecovery();
app.MapTwoFactor();
app.MapProfile();
app.MapPasskeys();

// Migrationen beim Start nur lokal; produktiv gehört das in das Deployment.
if (app.Environment.IsDevelopment() && !string.IsNullOrEmpty(app.Configuration.GetConnectionString("appdb")))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

public partial class Program;
