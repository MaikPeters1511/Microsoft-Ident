using App.Application.Abstractions;
using App.Infrastructure.Database;
using App.Infrastructure.Delivery;
using App.Infrastructure.Identity;
using App.Infrastructure.Mail;
using App.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure;

public static class DependencyInjection
{
    public static IdentityBuilder AddAccountIdentity(this IServiceCollection services)
    {
        services.AddTransient<ConfirmationTokenProvider>();
        services.AddTransient<PasswordResetTokenProvider>();
        return services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // Benutzername ist die E-Mail-Adresse; geprüft wird sie durch EmailAddress in der Domain.
                options.User.AllowedUserNameCharacters = "";
                options.SignIn.RequireConfirmedAccount = true;
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
                options.Tokens.EmailConfirmationTokenProvider = ConfirmationTokenProvider.Name;
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.Name;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddTokenProvider<ConfirmationTokenProvider>(ConfirmationTokenProvider.Name)
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.Name)
            .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(TokenOptions.DefaultAuthenticatorProvider)
            .AddSignInManager<AccountSignInManager>();
    }

    public static IServiceCollection AddAccountSessions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "__Host-session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            // API statt Webseiten: keine Weiterleitungen. Events einzeln setzen, sonst geht
            // die Prüfung des Security Stamps (OnValidatePrincipal) verloren.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
        {
            options.Cookie.Name = "__Host-2fa";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
            options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            options.SlidingExpiration = false;
        });
        var interval = configuration.GetValue("Auth:SecurityStampInterval", TimeSpan.FromMinutes(1));
        if (interval <= TimeSpan.Zero || interval > TimeSpan.FromMinutes(1))
            throw new InvalidOperationException("Auth:SecurityStampInterval muss größer als 0 und höchstens 1 Minute sein.");
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = interval);
        return services;
    }

    public static IServiceCollection AddAccountPasskeys(this IServiceCollection services, IConfiguration configuration)
    {
        // Pflichtwert: Ohne ihn bestimmte der Host-Header die Relying-Party-ID.
        var serverDomain = configuration["Passkeys:ServerDomain"];
        if (string.IsNullOrWhiteSpace(serverDomain))
            throw new InvalidOperationException("Passkeys:ServerDomain ist nicht konfiguriert.");
        var origin = new Uri(configuration["App:PublicUrl"]
            ?? throw new InvalidOperationException("App:PublicUrl ist nicht konfiguriert."))
            .GetLeftPart(UriPartial.Authority);

        services.Configure<IdentityPasskeyOptions>(options =>
        {
            options.ServerDomain = serverDomain;
            options.UserVerificationRequirement = "required";
            options.ResidentKeyRequirement = "required";
            // Strenger als der Standard, der auch Subdomains zulässt.
            options.ValidateOrigin = context => ValueTask.FromResult(!context.CrossOrigin && context.Origin == origin);
        });
        return services;
    }

    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
    {
        // Ohne Connection String (API-Tests ohne Datenbank) bleibt der Provider unverbunden.
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("appdb")));
        builder.Services.AddAccountIdentity()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddUserStore<ProtectedUserStore>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        var dataProtection = builder.Services.AddDataProtection().SetApplicationName("App");
        // Lokal liegen die Schlüssel im Benutzerprofil; sonst ist ein Verzeichnis Pflicht (ProductionSettings).
        if (builder.Configuration["DataProtection:KeysPath"] is { } keys && !string.IsNullOrWhiteSpace(keys))
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keys));
        if (KeyEncryption.Current(builder.Configuration) is { } certificate)
        {
            dataProtection.ProtectKeysWithCertificate(certificate)
                .UnprotectKeysWithAnyCertificate([certificate, .. KeyEncryption.Previous(builder.Configuration)]);
            builder.Services.AddHostedService<KeyRingCheck>();
        }
        builder.Services.AddScoped<IAccountDirectory, AccountDirectory>();
        builder.Services.AddScoped<ICredentialService, CredentialService>();
        builder.Services.AddScoped<IUnknownSignInStore, UnknownSignInStore>();
        builder.Services.AddSingleton<RegistrationFailures>();
        if (!string.IsNullOrEmpty(builder.Configuration.GetConnectionString("appdb")))
        {
            if (!builder.Environment.IsDevelopment()) builder.Services.AddHostedService<RestoreCheck>();
            builder.Services.AddHostedService<UnknownSignInCleanup>();
            builder.Services.AddHostedService(services => services.GetRequiredService<RegistrationFailures>());
        }
        builder.Services.AddScoped<ISessionService, SessionService>();
        builder.Services.AddScoped<ISessionRevocation, SessionRevocation>();
        builder.Services.AddScoped<ISecondFactorService, SecondFactorService>();
        builder.Services.AddScoped<IProfileStore, ProfileStore>();
        builder.Services.AddScoped<IPasskeyService, PasskeyService>();
        builder.Services.AddScoped<IAdministrationStore, AdministrationStore>();
        builder.Services.AddScoped<IAccountDeletionStore, AccountDeletionStore>();
        builder.Services.AddScoped<IMessageHistory, MessageHistory>();
        builder.Services.AddScoped<IAccountExport, AccountExport>();
        builder.Services.AddAccountPasskeys(builder.Configuration);
        builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
        return builder;
    }
}
