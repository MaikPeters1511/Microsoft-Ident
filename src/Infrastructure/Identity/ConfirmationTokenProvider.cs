using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace App.Infrastructure.Identity;

// Eigener Provider, weil Bestätigung (24 h) und Wiederherstellung (1 h) verschiedene Laufzeiten haben.
public sealed class ConfirmationTokenOptions : DataProtectionTokenProviderOptions
{
    public ConfirmationTokenOptions()
    {
        Name = ConfirmationTokenProvider.Name;
        TokenLifespan = TimeSpan.FromHours(24);
    }
}

public sealed class ConfirmationTokenProvider(
    IDataProtectionProvider protection,
    IOptions<ConfirmationTokenOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger)
{
    public new const string Name = "EmailConfirmation";
}
