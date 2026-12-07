using DailyBudget.Domain.Constants;
using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DailyBudget.Infrastructure.Persistence;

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
            // Altın Türleri (IntegrationHub ile birebir uyumlu 16 çeşit)
            new() { Code = GoldCodes.Gram, Name = "Gram Altın", Currency = "TRY", SortOrder = 1 },
            new() { Code = GoldCodes.Has, Name = "Has Altın", Currency = "TRY", SortOrder = 2 },
            new() { Code = GoldCodes.Ayar22, Name = "22 Ayar Bilezik", Currency = "TRY", SortOrder = 3 },
            new() { Code = GoldCodes.Ayar18, Name = "18 Ayar Altın", Currency = "TRY", SortOrder = 4 },
            new() { Code = GoldCodes.Ayar14, Name = "14 Ayar Altın", Currency = "TRY", SortOrder = 5 },
            new() { Code = GoldCodes.Quarter, Name = "Çeyrek Altın", Currency = "TRY", SortOrder = 6 },
            new() { Code = GoldCodes.Half, Name = "Yarım Altın", Currency = "TRY", SortOrder = 7 },
            new() { Code = GoldCodes.Full, Name = "Tam Altın", Currency = "TRY", SortOrder = 8 },
            new() { Code = GoldCodes.Cumhuriyet, Name = "Cumhuriyet Altını", Currency = "TRY", SortOrder = 9 },
            new() { Code = GoldCodes.Ata, Name = "Ata Altın", Currency = "TRY", SortOrder = 10 },
            new() { Code = GoldCodes.Resat, Name = "Reşat Altın", Currency = "TRY", SortOrder = 11 },
            new() { Code = GoldCodes.Hamit, Name = "Hamit Altın", Currency = "TRY", SortOrder = 12 },
            new() { Code = GoldCodes.Gremse, Name = "Gremse Altın", Currency = "TRY", SortOrder = 13 },
            new() { Code = GoldCodes.IkiBucuk, Name = "İkibuçuk Altın", Currency = "TRY", SortOrder = 14 },
            new() { Code = GoldCodes.Besli, Name = "Beşli Altın", Currency = "TRY", SortOrder = 15 },
            new() { Code = GoldCodes.Ounce, Name = "Ons Altın", Currency = "TRY", SortOrder = 16 },

            // Döviz Türleri (TCMB / IntegrationHub ile uyumlu)
            new() { Code = "USD", Name = "Amerikan Doları (USD)", Currency = "TRY", SortOrder = 17 },
            new() { Code = "EUR", Name = "Euro (EUR)", Currency = "TRY", SortOrder = 18 },
            new() { Code = "GBP", Name = "İngiliz Sterlini (GBP)", Currency = "TRY", SortOrder = 19 },
            new() { Code = "CHF", Name = "İsviçre Frangı (CHF)", Currency = "TRY", SortOrder = 20 },
            new() { Code = "CAD", Name = "Kanada Doları (CAD)", Currency = "TRY", SortOrder = 21 },
            new() { Code = "AUD", Name = "Avustralya Doları (AUD)", Currency = "TRY", SortOrder = 22 },
            new() { Code = "JPY", Name = "Japon Yeni (JPY)", Currency = "TRY", SortOrder = 23 },
            new() { Code = "SEK", Name = "İsveç Kronu (SEK)", Currency = "TRY", SortOrder = 24 },
            new() { Code = "NOK", Name = "Norveç Kronu (NOK)", Currency = "TRY", SortOrder = 25 },
            new() { Code = "DKK", Name = "Danimarka Kronu (DKK)", Currency = "TRY", SortOrder = 26 },
            new() { Code = "SAR", Name = "Suudi Riyali (SAR)", Currency = "TRY", SortOrder = 27 },
            new() { Code = "AED", Name = "BAE Dirhemi (AED)", Currency = "TRY", SortOrder = 28 },
            new() { Code = "KWD", Name = "Kuveyt Dinarı (KWD)", Currency = "TRY", SortOrder = 29 },
            new() { Code = "QAR", Name = "Katar Riyali (QAR)", Currency = "TRY", SortOrder = 30 },
            new() { Code = "RUB", Name = "Rus Rublesi (RUB)", Currency = "TRY", SortOrder = 31 },
            new() { Code = "CNY", Name = "Çin Yuanı (CNY)", Currency = "TRY", SortOrder = 32 }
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
