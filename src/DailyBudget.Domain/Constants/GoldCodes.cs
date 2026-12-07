namespace DailyBudget.Domain.Constants;

public static class GoldCodes
{
    public const string Gram = "GOLD";
    public const string Has = "GOLD_HAS";
    public const string Ayar22 = "GOLD_22AYAR";
    public const string Ayar18 = "GOLD_18AYAR";
    public const string Ayar14 = "GOLD_14AYAR";
    public const string Ounce = "GOLD_ONS";
    public const string Quarter = "GOLD_CEYREK";
    public const string Half = "GOLD_YARIM";
    public const string Full = "GOLD_TAM";
    public const string Cumhuriyet = "GOLD_CUMHURIYET";
    public const string Ata = "GOLD_ATA";
    public const string Resat = "GOLD_RESAT";
    public const string Hamit = "GOLD_HAMIT";
    public const string Gremse = "GOLD_GREMSE";
    public const string IkiBucuk = "GOLD_IKIBUCUK";
    public const string Besli = "GOLD_BESLI";

    /// <summary>1 birim altının gram karşılığı. Yalnızca kendi biriminiz için gerçek fiyat yoksa çevirmek için kullanılır.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> GramsPerUnit = new Dictionary<string, decimal>
    {
        [Gram] = 1m,
        [Has] = 1m,
        [Ayar22] = 0.916m,
        [Ayar18] = 0.750m,
        [Ayar14] = 0.585m,
        [Ounce] = 31.1035m,
        [Quarter] = 1.75m,
        [Half] = 3.5m,
        [Full] = 7m,
        [Cumhuriyet] = 7.216m,
        [Ata] = 7.216m,
        [Resat] = 7.216m,
        [Hamit] = 7.216m,
        [Gremse] = 17.5m,
        [IkiBucuk] = 17.5m,
        [Besli] = 35m
    };

    public static bool IsGold(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var normalized = code.Trim().ToUpperInvariant();
        return normalized == "GOLD" || normalized.StartsWith("GOLD_", StringComparison.Ordinal);
    }
}
