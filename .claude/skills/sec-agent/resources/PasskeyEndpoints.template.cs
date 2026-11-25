// ASP.NET Core 11 Identity mit Passkeys (WebAuthn), Minimal API für eine SPA.
// Infrastructure/Web-Layer. ApplicationUser und AppDbContext an das Projekt anpassen.
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace App.Api.Auth;

public record PasskeyCredentialRequest(string CredentialJson);

/// <summary>
/// Pflicht: Identity hält den Vorgang nur im Cookie. Antwort und Cookie lassen sich sonst erneut einspielen.
/// Umsetzung: Hash der Challenge aus clientDataJSON in eine Tabelle mit Primärschlüssel einfügen
/// (INSERT ... ON CONFLICT DO NOTHING) und nur bei genau einer eingefügten Zeile true liefern.
/// </summary>
public interface IPasskeyCeremonyLog
{
    Task<bool> TryConsumeAsync(string credentialJson);
}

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
            PasskeyCredentialRequest request, HttpContext http, IPasskeyCeremonyLog ceremonies,
            UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();

            var attestation = await signIn.PerformPasskeyAttestationAsync(request.CredentialJson);
            if (!attestation.Succeeded || attestation.UserEntity.Id != await users.GetUserIdAsync(user)
                || !await ceremonies.TryConsumeAsync(request.CredentialJson))
                return Results.BadRequest();

            var stored = await users.AddOrUpdatePasskeyAsync(user, attestation.Passkey);
            return stored.Succeeded ? Results.NoContent() : Results.BadRequest();
        }).RequireAuthorization();

        // Anmeldung: bewusst anonym. user = null -> kein Rückschluss auf vorhandene Konten.
        group.MapPost("/request-options", async (SignInManager<ApplicationUser> signIn) =>
            Results.Content(await signIn.MakePasskeyRequestOptionsAsync(null), "application/json"))
            .AllowAnonymous();

        // Nicht PasskeySignInAsync: Es blockiert bei automatischer Sperre (die Fremde auslösen können)
        // und erlaubt weder Einmal-Verwendung noch eigene Sitzungsdaten.
        group.MapPost("/sign-in", async (PasskeyCredentialRequest request, IPasskeyCeremonyLog ceremonies,
            UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) =>
        {
            PasskeyAssertionResult<ApplicationUser> assertion;
            try
            {
                assertion = await signIn.PerformPasskeyAssertionAsync(request.CredentialJson);
            }
            catch (InvalidOperationException)
            {
                return Results.Unauthorized(); // kein passender Vorgang offen
            }

            if (!assertion.Succeeded || !await ceremonies.TryConsumeAsync(request.CredentialJson))
                return Results.Unauthorized();
            // Die Prüfung berücksichtigt den Kontostatus nicht.
            if (!await users.IsEmailConfirmedAsync(assertion.User))
                return Results.Unauthorized();

            var stored = await users.AddOrUpdatePasskeyAsync(assertion.User, assertion.Passkey); // Signaturzähler
            if (!stored.Succeeded) return Results.Unauthorized();
            await signIn.SignInAsync(assertion.User, isPersistent: false);
            return Results.NoContent();
        }).AllowAnonymous();

        return app;
    }
}
