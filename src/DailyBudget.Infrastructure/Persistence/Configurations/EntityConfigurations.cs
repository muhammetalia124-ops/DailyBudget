using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DailyBudget.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserName).HasMaxLength(32).IsRequired();
        b.Property(x => x.UserNameNormalized).HasMaxLength(32).IsRequired();
        b.Property(x => x.Email).HasMaxLength(254).IsRequired();
        b.Property(x => x.EmailNormalized).HasMaxLength(254).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(100).IsRequired();
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.IsActive).HasDefaultValue(true);

        b.HasIndex(x => x.EmailNormalized).IsUnique();
        b.HasIndex(x => x.UserNameNormalized).IsUnique();

        b.HasMany(x => x.Categories).WithOne(c => c.User!).HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Transactions).WithOne(t => t.User!).HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Assets).WithOne(a => a.User!).HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.RefreshTokens).WithOne(r => r.User!).HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.VerificationCodes).WithOne(v => v.User!).HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(64).IsRequired();
        b.Property(x => x.Color).HasMaxLength(9);
        b.Property(x => x.Icon).HasMaxLength(8);
        b.HasIndex(x => new { x.UserId, x.Name });

        // Kategori silinince hareketler silinmez, kategori boş ("Kategorisiz") kalır.
        b.HasMany(x => x.Transactions).WithOne(t => t.Category!).HasForeignKey(t => t.CategoryId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> b)
    {
        b.ToTable("Transactions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.UserId, x.Date });
        b.HasIndex(x => new { x.UserId, x.Type });
        b.HasIndex(x => new { x.UserId, x.CategoryId });
    }
}

public class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> b)
    {
        b.ToTable("Assets");
        b.HasKey(x => x.Id);
        b.Property(x => x.AssetType).HasMaxLength(32).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 4);
        b.Property(x => x.PurchasePrice).HasPrecision(18, 2);
        b.Property(x => x.Note).HasMaxLength(250);
        b.HasIndex(x => x.UserId);
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.ReplacedByHash).HasMaxLength(128);
        b.Property(x => x.UserAgent).HasMaxLength(255);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
    }
}

public class VerificationCodeConfiguration : IEntityTypeConfiguration<VerificationCode>
{
    public void Configure(EntityTypeBuilder<VerificationCode> b)
    {
        b.ToTable("VerificationCodes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.CodeHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.LinkTokenHash).HasMaxLength(128).IsRequired();
        b.HasIndex(x => x.LinkTokenHash);
        b.HasIndex(x => new { x.UserId, x.Purpose });
    }
}

public class TemplateCategoryConfiguration : IEntityTypeConfiguration<TemplateCategory>
{
    public void Configure(EntityTypeBuilder<TemplateCategory> b)
    {
        b.ToTable("TemplateCategories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(64).IsRequired();
        b.Property(x => x.Color).HasMaxLength(9);
        b.Property(x => x.Icon).HasMaxLength(8);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public class AssetTypeDefinitionConfiguration : IEntityTypeConfiguration<AssetTypeDefinition>
{
    public void Configure(EntityTypeBuilder<AssetTypeDefinition> b)
    {
        b.ToTable("AssetTypeDefinitions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Name).HasMaxLength(64).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(10).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}
