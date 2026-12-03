using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Infrastructure.Persistence;

public sealed class UserDbContext(DbContextOptions<UserDbContext> options) : DbContext(options)
{
    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();
    public DbSet<EmailChallenge> EmailChallenges => Set<EmailChallenge>();
    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();
    public DbSet<BudgetCategory> Categories => Set<BudgetCategory>();
    public DbSet<FinancialTransaction> Transactions => Set<FinancialTransaction>();
    public DbSet<SpendingBudget> Budgets => Set<SpendingBudget>();
    public DbSet<SavingsGoal> Goals => Set<SavingsGoal>();
    public DbSet<RecurringRule> RecurringRules => Set<RecurringRule>();
    public DbSet<RecurringOccurrence> RecurringOccurrences => Set<RecurringOccurrence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Email).IsUnique();
            entity.Property(x => x.Email).HasMaxLength(320).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(100);
            entity.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<RefreshSession>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasOne(x => x.User).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailChallenge>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.Purpose, x.ExpiresAt });
            entity.HasOne(x => x.User).WithMany(x => x.EmailChallenges)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FinancialAccount>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.UserId);
            entity.Property(x => x.OpeningBalance).HasPrecision(18, 4);
            entity.Property(x => x.CreditLimit).HasPrecision(18, 4);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Kind).HasMaxLength(32);
        });

        modelBuilder.Entity<BudgetCategory>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.Name }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(80);
            entity.Property(x => x.Kind).HasMaxLength(16);
        });

        modelBuilder.Entity<FinancialTransaction>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.OccurredOn });
            entity.Property(x => x.Amount).HasPrecision(18, 4);
            entity.Property(x => x.AssetQuantity).HasPrecision(18, 6);
            entity.Property(x => x.UnitPriceAtTransaction).HasPrecision(18, 6);
            entity.Property(x => x.ExchangeRate).HasPrecision(18, 8);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Type).HasMaxLength(24);
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.Property(x => x.AssetType).HasMaxLength(80);
        });

        modelBuilder.Entity<SpendingBudget>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.CategoryId, x.Period }).IsUnique();
            entity.Property(x => x.LimitAmount).HasPrecision(18, 4);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Period).HasMaxLength(16);
        });

        modelBuilder.Entity<SavingsGoal>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.UserId);
            entity.Property(x => x.TargetAmount).HasPrecision(18, 4);
            entity.Property(x => x.SavedAmount).HasPrecision(18, 4);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Name).HasMaxLength(120);
        });

        modelBuilder.Entity<RecurringRule>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.IsActive, x.NextRunOn });
            entity.Property(x => x.Amount).HasPrecision(18, 4);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Type).HasMaxLength(24);
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Frequency).HasMaxLength(16);
        });

        modelBuilder.Entity<RecurringOccurrence>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.UserId, x.RuleId, x.ScheduledOn }).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.Status, x.ScheduledOn });
            entity.Property(x => x.Type).HasMaxLength(24);
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Amount).HasPrecision(18, 4);
            entity.Property(x => x.CurrencyCode).HasMaxLength(12);
            entity.Property(x => x.Status).HasMaxLength(16);
        });
    }
}
