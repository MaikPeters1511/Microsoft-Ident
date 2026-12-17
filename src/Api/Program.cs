using App.Api;
using App.Api.Delivery;
using App.Api.Endpoints;
using App.Api.OpenApi;
using App.Api.Operations;
using App.Api.Security;
using App.Application.Abstractions;
using App.Application.Features.Administration;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Application.Features.Session;
using App.Infrastructure;
using App.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Wolverine;

// Dasselbe Image führt auch den Schema-Schritt und die Prüfung des Containers aus.
if (args is [var command] && (command is "migrate" or "healthcheck" || DeliveryCommands.Names.Contains(command)
    || SessionCommands.Names.Contains(command) || DeletionCommands.Names.Contains(command)))
{
    var settings = new ConfigurationBuilder().AddEnvironmentVariables()
        .AddKeyPerFile("/run/secrets", optional: true).Build();
    return command switch
    {
        "migrate" => await Commands.MigrateAsync(settings,
            production: Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "Development"),
        "healthcheck" => await Commands.CheckAsync(settings),
        "sessions-end-all" => await SessionCommands.RunAsync(settings),
        "account-deletions-check" => await DeletionCommands.RunAsync(settings),
        _ => await DeliveryCommands.RunAsync(command, settings),
    };
}

var builder = WebApplication.CreateBuilder(args);
// Geheimnisse als Dateien, etwa "ConnectionStrings__appdb". Lokal gibt es den Ordner nicht.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
// Vor allem anderen, damit die Meldung alle fehlenden Einstellungen nennt.
if (!builder.Environment.IsDevelopment()) ProductionSettings.Ensure(builder.Configuration);
builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddApiDocumentation();
builder.Services.AddSpaAntiforgery();
builder.Services.AddAuthRateLimit();
builder.Services.AddTrustedProxy(builder.Configuration);
if (!string.IsNullOrEmpty(builder.Configuration.GetConnectionString("appdb")))
    builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.AddInfrastructure();
builder.Services.AddScoped<IMailOutbox, WolverineMailOutbox>();
builder.Services.AddScoped<IPendingMail, WolverinePendingMail>();
builder.Services.AddScoped<IRegistrationQueue, WolverineRegistrationQueue>();
builder.Services.AddSingleton<MailQuota>();
// Bewusst nicht konfigurierbar: Eine Einstellung könnte den Schutz unbemerkt abschalten.
builder.Services.AddSingleton(new AttemptSlot(TimeSpan.FromMilliseconds(100), TimeProvider.System));
builder.Services.AddSingleton(new PublicUrl(new Uri(builder.Configuration["App:PublicUrl"]
    ?? throw new InvalidOperationException("App:PublicUrl ist nicht konfiguriert."))));
builder.Services.AddSingleton(InitialAdministrator.From(builder.Configuration["Admin:InitialEmail"]));
builder.Host.UseWolverine(options =>
{
    options.Discovery.IncludeAssembly(typeof(RegisterAccount).Assembly);
    // Seit Wolverine 7 lädt die Produktion vorab erzeugten Code. Wir erzeugen ihn wie bisher beim ersten Gebrauch.
    options.CodeGeneration.TypeLoadMode = JasperFx.CodeGeneration.TypeLoadMode.Auto;
    // UserManager braucht IServiceProvider, und AddDbContext registriert eine Factory.
    // Gezielte Ausnahme statt die ServiceLocationPolicy global zu lockern.
    options.CodeGeneration.AlwaysUseServiceLocationFor<IAccountDirectory>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<ICredentialService>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<ISecondFactorService>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IProfileStore>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IPasskeyService>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IAdministrationStore>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IUnknownSignInStore>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<ISessionRevocation>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IAccountDeletionStore>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IPendingMail>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IMessageHistory>();
    options.CodeGeneration.AlwaysUseServiceLocationFor<IAccountExport>();
    // Gespeichert wird nur die Mail; alles andere wird nach einem Fehler verworfen (DeliveryPolicy).
    options.UseDeliveryRules();
    // Ohne Connection String (API-Tests) bleibt die Zustellung im Arbeitsspeicher.
    if (builder.Configuration.GetConnectionString("appdb") is { Length: > 0 } storage)
        options.UseStorage(storage, createStorage: builder.Environment.IsDevelopment());
});
builder.Services.AddAccountSessions(builder.Configuration);
// Nur mit Datenbank: Ohne sie gibt es nichts zu löschen.
if (!string.IsNullOrEmpty(builder.Configuration.GetConnectionString("appdb")))
    builder.Services.AddHostedService<AccountDeletionService>();
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddAdminAccess();

var app = builder.Build();
// Zuerst: Alles Weitere soll die Adresse und das Protokoll der Besucher sehen.
app.UseForwardedHeaders();
app.UseHealthPort(app.Configuration);
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    AuthRateLimit.EnsureNotRaised(app.Configuration);
    app.UseHsts();
}
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseRateLimiter();
app.UseApiAntiforgery();
app.UseRevokedSessionProtection();
app.UseAuthorization();
app.MapDefaultEndpoints();
app.MapAntiforgeryToken();
app.MapRegistration();
app.MapSession();
app.MapAccount();
app.MapRecovery();
app.MapTwoFactor();
app.MapProfile();
app.MapPasskeys();
app.MapAdmin();
// Beschreibung der API nur in der Entwicklung.
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

var hasDatabase = !string.IsNullOrEmpty(app.Configuration.GetConnectionString("appdb"));
// Migrationen beim Start nur lokal; produktiv gehört das in das Deployment.
if (hasDatabase && app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Wolverine nimmt Nachrichten erst nach dem Start an.
await app.StartAsync();
if (hasDatabase)
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    // Nur hier entsteht der erste Administrator: Das Konto muss dann bestätigt sein und einen zweiten Faktor haben.
    await EnsureInitialAdministratorHandler.Handle(new(), services.GetRequiredService<InitialAdministrator>(),
        services.GetRequiredService<IAccountDirectory>(), services.GetRequiredService<IAdministrationStore>(),
        services.GetRequiredService<IPasskeyService>(), services.GetRequiredService<IMailOutbox>());
}
await app.WaitForShutdownAsync();
return 0;

public partial class Program;
