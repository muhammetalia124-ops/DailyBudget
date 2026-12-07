namespace DailyBudget.Domain.Constants;

public static class GoldCodes
{
    public const string Gram = "GOLD";
    public const string Quarter = "GOLD_CEYREK";
    public const string Half = "GOLD_YARIM";
    public const string Full = "GOLD_TAM";
    public const string Ata = "GOLD_ATA";
    public const string Resat = "GOLD_RESAT";

    /// <summary>1 birim altının gram karşılığı. Yalnızca kendi biriminiz için gerçek fiyat yoksa çevirmek için kullanılır.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> GramsPerUnit = new Dictionary<string, decimal>
    {
        [Gram] = 1m,
        [Quarter] = 1.75m,
        [Half] = 3.5m,
        [Full] = 7m,
        [Ata] = 7.216m,
        [Resat] = 7.216m
    };

    public static bool IsGold(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var normalized = code.Trim().ToUpperInvariant();
        return normalized == "GOLD" || normalized.StartsWith("GOLD_", StringComparison.Ordinal);
    }
}
