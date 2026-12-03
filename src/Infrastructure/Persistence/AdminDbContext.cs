using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Infrastructure.Persistence;

public sealed class AdminDbContext(DbContextOptions<AdminDbContext> options) : DbContext(options)
{
    public DbSet<AdminAccount> Admins => Set<AdminAccount>();
    public DbSet<AdminRefreshSession> RefreshSessions => Set<AdminRefreshSession>();
    public DbSet<AdminEmailChallenge> EmailChallenges => Set<AdminEmailChallenge>();
    public DbSet<AdminAuditEntry> AuditEntries => Set<AdminAuditEntry>();
    public DbSet<CategoryTemplate> CategoryTemplates => Set<CategoryTemplate>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdminAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Email).IsUnique();
            entity.Property(x => x.Email).HasMaxLength(320).IsRequired();
            entity.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<AdminRefreshSession>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasOne(x => x.Admin).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AdminEmailChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.AdminId, x.ExpiresAt });
            entity.HasOne(x => x.Admin).WithMany()
                .HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AdminAuditEntry>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.CreatedAt);
            entity.Property(x => x.Action).HasMaxLength(80);
            entity.Property(x => x.Target).HasMaxLength(200);
        });

        modelBuilder.Entity<CategoryTemplate>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.Name, x.Kind }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(80);
            entity.Property(x => x.Kind).HasMaxLength(16);
        });
    }
}
