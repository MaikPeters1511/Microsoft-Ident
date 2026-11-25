// ASP.NET Core 11 Identity mit Passkeys (WebAuthn), Minimal API für eine SPA.
// Infrastructure/Web-Layer. ApplicationUser und AppDbContext an das Projekt anpassen.
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace App.Api.Auth;

public record PasskeyCredentialRequest(string CredentialJson);

public static class PasskeyEndpoints
{
    public static IServiceCollection AddPasskeyIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddAuthorization();
        services.AddAntiforgery(options => options.HeaderName = "X-XSRF-TOKEN");

        services.AddIdentityCore<ApplicationUser>(options =>
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        var serverDomain = configuration["Passkeys:ServerDomain"]
            ?? throw new InvalidOperationException("Passkeys:ServerDomain ist nicht konfiguriert.");

        services.Configure<IdentityPasskeyOptions>(options =>
        {
            options.ServerDomain = serverDomain;
            options.UserVerificationRequirement = "required";
            options.ResidentKeyRequirement = "required";
        });

        return services;
    }

    // Zusätzlich im Host: UseAuthentication, UseAuthorization, Rate-Limiter-Policy "auth",
    // AllowedHosts und ein Endpoint, der das Antiforgery-Token an die SPA ausliefert.
    public static IEndpointRouteBuilder MapPasskeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/passkeys")
            .RequireRateLimiting("auth")
            .AddEndpointFilter(async (context, next) =>
            {
                var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
                return await antiforgery.IsRequestValidAsync(context.HttpContext)
                    ? await next(context)
                    : Results.BadRequest();
            });

        // Registrierung: nur angemeldet. Eine Prüfung auf kürzliche Anmeldung hier ergänzen.
        group.MapPost("/creation-options", async (
            HttpContext http, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();

            var name = await users.GetUserNameAsync(user) ?? await users.GetUserIdAsync(user);
            var json = await signIn.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity
            {
                Id = await users.GetUserIdAsync(user),
                Name = name,
                DisplayName = name
            });
            return Results.Content(json, "application/json");
        }).RequireAuthorization();

        group.MapPost("/register", async (
            PasskeyCredentialRequest request, HttpContext http,
            UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();

            var attestation = await signIn.PerformPasskeyAttestationAsync(request.CredentialJson);
            if (!attestation.Succeeded || attestation.UserEntity.Id != await users.GetUserIdAsync(user))
                return Results.BadRequest();

            var stored = await users.AddOrUpdatePasskeyAsync(user, attestation.Passkey);
            return stored.Succeeded ? Results.NoContent() : Results.BadRequest();
        }).RequireAuthorization();

        // Anmeldung: bewusst anonym. user = null -> kein Rückschluss auf vorhandene Konten.
        group.MapPost("/request-options", async (SignInManager<ApplicationUser> signIn) =>
            Results.Content(await signIn.MakePasskeyRequestOptionsAsync(null), "application/json"))
            .AllowAnonymous();

        group.MapPost("/sign-in", async (PasskeyCredentialRequest request, SignInManager<ApplicationUser> signIn) =>
        {
            // Ohne vorheriges request-options wirft PasskeySignInAsync eine InvalidOperationException
            // (zentrale Fehlerbehandlung). Abgelaufener State ergibt SignInResult.Failed.
            var result = await signIn.PasskeySignInAsync(request.CredentialJson);
            return result.Succeeded ? Results.NoContent() : Results.Unauthorized();
        }).AllowAnonymous();

        return app;
    }
}
