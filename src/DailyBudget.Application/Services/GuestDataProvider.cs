using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs.Assets;
using DailyBudget.Application.DTOs.Categories;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.Services;

/// <summary>
/// Misafir için örnek veriler. Veritabanına yazmaz, güncel kur API'sini çağırmaz.
/// </summary>
public class GuestDataProvider : IGuestDataProvider
{
    private static readonly IReadOnlyDictionary<string, decimal> SamplePrices = new Dictionary<string, decimal>
    {
        ["GOLD"] = 3150m,
        ["GOLD_CEYREK"] = 5512.5m,
        ["GOLD_YARIM"] = 11025m,
        ["GOLD_TAM"] = 22050m,
        ["GOLD_ATA"] = 22731m,
        ["GOLD_RESAT"] = 22731m,
        ["USD"] = 42.5m,
        ["EUR"] = 47.8m,
        ["GBP"] = 55.3m
    };

    private static readonly IReadOnlyList<CategoryDto> Categories = new List<CategoryDto>
    {
        new(GuidCount(1), "Maaş", "#16a34a", "💰", 1, 2),
        new(GuidCount(2), "Market", "#2563eb", "🛒", 2, 8),
        new(GuidCount(3), "Fatura", "#7c3aed", "🧾", 3, 4),
        new(GuidCount(4), "Kira", "#dc2626", "🏠", 4, 2),
        new(GuidCount(5), "Ulaşım", "#f59e0b", "🚌", 5, 6),
        new(GuidCount(6), "Eğlence", "#ec4899", "🎬", 6, 3),
        new(GuidCount(7), "Sağlık", "#0891b2", "💊", 7, 2),
        new(GuidCount(8), "Birikim", "#eab308", "🏦", 8, 2)
    };

    private static Guid GuidCount(int i) => new($"{i:D4}0000-0000-0000-0000-00000000{i:D4}");

    private static IReadOnlyList<TransactionDto> BuildTransactions(int year, int month)
    {
        var items = new List<(int Day, decimal Amount, TransactionType Type, string Category, string Description)>
        {
            (1, 65000m, TransactionType.Income, "Maaş", "Aylık maaş"),
            (2, 18500m, TransactionType.Expense, "Kira", "Kira ödemesi"),
            (3, 2450m, TransactionType.Expense, "Market", "Haftalık market"),
            (4, 780m, TransactionType.Expense, "Ulaşım", "Aylık abonman"),
            (5, 1250m, TransactionType.Expense, "Fatura", "Elektrik faturası"),
            (6, 420m, TransactionType.Expense, "Eğlence", "Sinema"),
            (7, 3400m, TransactionType.Expense, "Market", "Market"),
            (8, 260m, TransactionType.Expense, "Sağlık", "Eczane"),
            (9, 4500m, TransactionType.Expense, "Birikim", "Altın alımı"),
            (10, 900m, TransactionType.Expense, "Ulaşım", "Benzin"),
            (11, 1890m, TransactionType.Expense, "Market", "Market"),
            (12, 320m, TransactionType.Expense, "Fatura", "İnternet"),
            (13, 5200m, TransactionType.Income, "Birikim", "Kira geliri"),
            (14, 640m, TransactionType.Expense, "Eğlence", "Kafe"),
            (15, 2100m, TransactionType.Expense, "Market", "Market")
        };

        return items.Select((x, index) =>
        {
            var cat = Categories.First(c => c.Name == x.Category);
            return new TransactionDto(
                new Guid($"aaaa0001-0000-0000-0000-{index:D12}"),
                x.Amount,
                x.Type,
                new DateOnly(year, month, Math.Min(x.Day, DateTime.DaysInMonth(year, month))),
                x.Description,
                cat.Id,
                cat.Name,
                cat.Color,
                cat.Icon,
                DateTimeOffset.UtcNow);
        }).OrderByDescending(t => t.Date).ToList();
    }

    private static (int Year, int Month) Normalize(int year, int month)
    {
        if (month is < 1 or > 12) month = DateTime.UtcNow.Month;
        if (year is < 1900 or > 2200) year = DateTime.UtcNow.Year;
        return (year, month);
    }

    public Task<MonthlySummaryDto> GetSummaryAsync(int year, int month, CancellationToken ct = default)
    {
        (year, month) = Normalize(year, month);
        var txs = BuildTransactions(year, month);
        var income = txs.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
        var expense = txs.Where(t => t.Type == TransactionType.Expense).Sum(t => t.Amount);

        var breakdown = txs.Where(t => t.Type == TransactionType.Expense)
            .GroupBy(t => t.CategoryId)
            .Select(g => new CategoryBreakdownItem(g.Key, g.First().CategoryName!, g.Sum(t => t.Amount), g.Count(), g.First().CategoryColor, g.First().CategoryIcon))
            .OrderByDescending(x => x.Total).ToList();

        var incomeBreakdown = txs.Where(t => t.Type == TransactionType.Income)
            .GroupBy(t => t.CategoryId)
            .Select(g => new CategoryBreakdownItem(g.Key, g.First().CategoryName!, g.Sum(t => t.Amount), g.Count(), g.First().CategoryColor, g.First().CategoryIcon))
            .OrderByDescending(x => x.Total).ToList();

        return Task.FromResult(new MonthlySummaryDto(year, month, income, expense, income - expense,
            breakdown, incomeBreakdown, txs.Take(5).ToList()));
    }

    public Task<PagedResult<TransactionDto>> GetTransactionsAsync(TransactionFilter filter, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var txs = BuildTransactions(now.Year, now.Month);

        if (filter.From.HasValue) txs = txs.Where(t => t.Date >= filter.From.Value).ToList();
        if (filter.To.HasValue) txs = txs.Where(t => t.Date <= filter.To.Value).ToList();
        if (filter.CategoryId.HasValue) txs = txs.Where(t => t.CategoryId == filter.CategoryId.Value).ToList();
        if (filter.Type.HasValue) txs = txs.Where(t => t.Type == filter.Type.Value).ToList();
        if (!string.IsNullOrWhiteSpace(filter.Search))
            txs = txs.Where(t => (t.Description ?? "").Contains(filter.Search, StringComparison.OrdinalIgnoreCase)
                              || (t.CategoryName ?? "").Contains(filter.Search, StringComparison.OrdinalIgnoreCase)).ToList();

        var page = Math.Max(filter.Page, 1);
        var size = Math.Clamp(filter.PageSize, 1, 100);
        var total = txs.Count;
        var items = txs.Skip((page - 1) * size).Take(size).ToList();
        return Task.FromResult(new PagedResult<TransactionDto>(items, total, page, size,
            (int)Math.Ceiling(total / (double)size)));
    }

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default)
        => Task.FromResult(Categories);

    public Task<AssetsOverviewDto> GetAssetsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var rates = new ExchangeRateResult(true, SamplePrices, null, DateTimeOffset.UtcNow, false);

        var definitions = new List<Domain.Entities.AssetTypeDefinition>
        {
            new() { Code = "GOLD", Name = "Gram Altın", Currency = "TRY" },
            new() { Code = "USD", Name = "Dolar", Currency = "TRY" },
            new() { Code = "EUR", Name = "Euro", Currency = "TRY" }
        };

        var assets = new List<Domain.Entities.Asset>
        {
            new() { AssetType = "GOLD", Quantity = 10, PurchasePrice = 2800m, PurchaseDate = DateOnly.FromDateTime(now.AddMonths(-4)), Note = "Uzun vadeli" },
            new() { AssetType = "USD", Quantity = 500, PurchasePrice = 38.5m, PurchaseDate = DateOnly.FromDateTime(now.AddMonths(-2)), Note = "Kumbara" },
            new() { AssetType = "EUR", Quantity = 200, PurchasePrice = 41.2m, PurchaseDate = DateOnly.FromDateTime(now.AddMonths(-1)), Note = null }
        };

        var items = assets.Select(a => AssetService.Map(a, definitions, rates)).ToList();
        var totalCost = items.Sum(i => i.Cost);
        var totalValue = items.Sum(i => i.CurrentTotalValue);

        var types = new List<AssetTypeDto>
        {
            new("GOLD", "Gram Altın", "TRY", 1),
            new("GOLD_CEYREK", "Çeyrek Altın", "TRY", 2),
            new("GOLD_YARIM", "Yarım Altın", "TRY", 3),
            new("GOLD_TAM", "Tam Altın", "TRY", 4),
            new("GOLD_ATA", "Ata Altın", "TRY", 5),
            new("GOLD_RESAT", "Reşat Altın", "TRY", 6),
            new("USD", "Dolar", "TRY", 7),
            new("EUR", "Euro", "TRY", 8),
            new("GBP", "Sterlin", "TRY", 9)
        };

        return Task.FromResult(new AssetsOverviewDto(items, totalCost, totalValue, totalValue - totalCost,
            true, null, DateTimeOffset.UtcNow, types));
    }
}
