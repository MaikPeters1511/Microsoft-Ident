using App.Domain.Accounts;
using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public string Language { get; set; } = "de";
    public Theme Theme { get; set; } = Theme.System;
    public ColorTheme ColorTheme { get; set; } = ColorTheme.Aurora;
    public string? DisplayName { get; set; }

    /// <summary>Administrative Sperre. Bewusst getrennt von LockoutEnd, damit sie den Passwort-Reset übersteht.</summary>
    public DateTimeOffset? BlockedAt { get; set; }

    /// <summary>
    /// Löschfrist: beantragt, fällig und Kennung der Löschung (für den Widerruf). Alle drei gesetzt oder keines.
    /// Bewusst getrennt von Sperren: Weder deren Ablauf noch ein Entsperren hebt die Löschfrist auf.
    /// </summary>
    public DateTimeOffset? DeletionRequestedAt { get; set; }
    public DateTimeOffset? DeletionDueAt { get; set; }
    public Guid? DeletionId { get; set; }
}
