using DailyBudget.Domain.Constants;
using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DailyBudget.Infrastructure.Persistence;

/// <summary>
/// Uygulama açılışında: bekleyen migration'lar uygulanır (tablolar otomatik kurulur),
/// hazır kategori listesi ve bilinen altın/döviz türleri eksikse eklenir.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitializer");

        await db.Database.MigrateAsync(ct);
        logger.LogInformation("Veritabanı migration'ları uygulandı.");

        if (!await db.TemplateCategories.AnyAsync(ct))
        {
            db.TemplateCategories.AddRange(
                new TemplateCategory { Name = "Maaş", Color = "#16a34a", Icon = "💰", SortOrder = 1 },
                new TemplateCategory { Name = "Market", Color = "#2563eb", Icon = "🛒", SortOrder = 2 },
                new TemplateCategory { Name = "Fatura", Color = "#7c3aed", Icon = "🧾", SortOrder = 3 },
                new TemplateCategory { Name = "Kira", Color = "#dc2626", Icon = "🏠", SortOrder = 4 },
                new TemplateCategory { Name = "Ulaşım", Color = "#f59e0b", Icon = "🚌", SortOrder = 5 },
                new TemplateCategory { Name = "Eğlence", Color = "#ec4899", Icon = "🎬", SortOrder = 6 },
                new TemplateCategory { Name = "Sağlık", Color = "#0891b2", Icon = "💊", SortOrder = 7 },
                new TemplateCategory { Name = "Birikim", Color = "#eab308", Icon = "🏦", SortOrder = 8 });
            logger.LogInformation("Varsayılan hazır kategoriler eklendi.");
        }

        var existingCodes = await db.AssetTypeDefinitions.Select(x => x.Code).ToListAsync(ct);
        var defaults = new List<AssetTypeDefinition>
        {
            new() { Code = GoldCodes.Gram, Name = "Gram Altın", Currency = "TRY", SortOrder = 1 },
            new() { Code = GoldCodes.Quarter, Name = "Çeyrek Altın", Currency = "TRY", SortOrder = 2 },
            new() { Code = GoldCodes.Half, Name = "Yarım Altın", Currency = "TRY", SortOrder = 3 },
            new() { Code = GoldCodes.Full, Name = "Tam Altın", Currency = "TRY", SortOrder = 4 },
            new() { Code = GoldCodes.Ata, Name = "Ata Altın", Currency = "TRY", SortOrder = 5 },
            new() { Code = GoldCodes.Resat, Name = "Reşat Altın", Currency = "TRY", SortOrder = 6 },
            new() { Code = "USD", Name = "Dolar", Currency = "TRY", SortOrder = 7 },
            new() { Code = "EUR", Name = "Euro", Currency = "TRY", SortOrder = 8 },
            new() { Code = "GBP", Name = "Sterlin", Currency = "TRY", SortOrder = 9 },
            new() { Code = "CHF", Name = "İsviçre Frangı", Currency = "TRY", SortOrder = 10 },
            new() { Code = "SAR", Name = "Suudi Riyali", Currency = "TRY", SortOrder = 11 },
            new() { Code = "AED", Name = "AED", Currency = "TRY", SortOrder = 12 }
        };

        var missing = defaults.Where(d => !existingCodes.Contains(d.Code, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count > 0)
        {
            db.AssetTypeDefinitions.AddRange(missing);
            logger.LogInformation("{Count} eksik birikim türü eklendi.", missing.Count);
        }

        if (db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(ct);
    }
}
