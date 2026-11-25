using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace App.Infrastructure.Identity;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<UsedChallenge> UsedPasskeyChallenges => Set<UsedChallenge>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<UsedChallenge>(entity =>
        {
            entity.ToTable("UsedPasskeyChallenges");
            // Der Primärschlüssel erzwingt die einmalige Verwendung.
            entity.HasKey(c => c.Hash);
            entity.HasIndex(c => c.UsedAt);
        });
    }
}
