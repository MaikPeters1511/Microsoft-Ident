using App.Application.Abstractions;
using App.Infrastructure.Identity;
using App.Infrastructure.Mail;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure;

public static class DependencyInjection
{
    public static IdentityBuilder AddAccountIdentity(this IServiceCollection services)
    {
        services.AddTransient<ConfirmationTokenProvider>();
        return services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = true;
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
                options.Tokens.EmailConfirmationTokenProvider = ConfirmationTokenProvider.Name;
            })
            .AddTokenProvider<ConfirmationTokenProvider>(ConfirmationTokenProvider.Name);
    }

    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
    {
        // Ohne Connection String (API-Tests ohne Datenbank) bleibt der Provider unverbunden.
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("appdb")));
        builder.Services.AddAccountIdentity().AddEntityFrameworkStores<AppDbContext>();
        builder.Services.AddDataProtection().SetApplicationName("App");
        builder.Services.AddScoped<IAccountDirectory, AccountDirectory>();
        builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
        return builder;
    }
}
