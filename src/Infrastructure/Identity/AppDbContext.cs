using App.Domain.Accounts;
using App.Infrastructure.Delivery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<UsedChallenge> UsedPasskeyChallenges => Set<UsedChallenge>();

    public DbSet<FailedRegistration> FailedRegistrations => Set<FailedRegistration>();

    /// <summary>Feste ID der einzigen gespeicherten Rolle.</summary>
    private const string AdministratorRoleId = "7b0f3c52-1f2e-4a8d-9c41-5d6e8a2b9f10";

    public DbSet<AdminAuditEntry> AdminAudit => Set<AdminAuditEntry>();

    public DbSet<UsedAuthenticatorCode> UsedAuthenticatorCodes => Set<UsedAuthenticatorCode>();

    public DbSet<UnknownSignIn> UnknownSignIns => Set<UnknownSignIn>();

    public DbSet<MessageHistoryEntry> MessageHistory => Set<MessageHistoryEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<IdentityRole>().HasData(new IdentityRole
        {
            Id = AdministratorRoleId,
            Name = AccountRoles.Administrator,
            NormalizedName = AccountRoles.Administrator.ToUpperInvariant(),
            ConcurrencyStamp = AdministratorRoleId, // fest, sonst sieht EF bei jedem Lauf eine Modelländerung
        });
        builder.Entity<ApplicationUser>().HasIndex(u => u.DeletionDueAt).HasFilter("\"DeletionDueAt\" IS NOT NULL");
        builder.Entity<MessageHistoryEntry>(entity =>
        {
            entity.ToTable("MessageHistory");
            entity.Property(e => e.AccountId).HasMaxLength(450); // wie die Kennung in AspNetUsers
            entity.HasIndex(e => e.AccountId);
        });
        builder.Entity<FailedRegistration>(entity =>
        {
            entity.ToTable("FailedRegistrations");
            entity.Property(f => f.Error).HasMaxLength(100);
            entity.HasIndex(f => f.At);
        });
        builder.Entity<UnknownSignIn>(entity =>
        {
            entity.ToTable("UnknownSignIns");
            entity.HasKey(u => u.Key);
            entity.Property(u => u.Key).HasMaxLength(64);
            entity.HasIndex(u => u.LastAttemptAt);
        });
        builder.Entity<UsedAuthenticatorCode>(entity =>
        {
            entity.ToTable("UsedAuthenticatorCodes");
            // Der Primärschlüssel erzwingt die einmalige Verwendung.
            entity.HasKey(c => new { c.AccountId, c.Hash });
            entity.HasIndex(c => c.UsedAt);
        });
        builder.Entity<AdminAuditEntry>(entity =>
        {
            entity.ToTable("AdminAudit");
            entity.Property(e => e.Action).HasMaxLength(40);
            entity.HasIndex(e => e.At);
        });
        builder.Entity<UsedChallenge>(entity =>
        {
            entity.ToTable("UsedPasskeyChallenges");
            // Der Primärschlüssel erzwingt die einmalige Verwendung.
            entity.HasKey(c => c.Hash);
            entity.HasIndex(c => c.UsedAt);
        });
    }
}
