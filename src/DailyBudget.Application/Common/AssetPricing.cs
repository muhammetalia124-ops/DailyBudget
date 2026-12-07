using DailyBudget.Application.Abstractions;
using DailyBudget.Domain.Constants;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.Common;

/// <summary>
/// Birikimin anlık TL değerini hesaplar. Fiyat API'den gelmezse alış değeri kullanılır
/// ve uygulama çökmez.
/// </summary>
public static class AssetPricing
{
    public static string NormalizeType(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new AppException("Birikim türü zorunludur.", 400, "validation");
        return code.Trim().ToUpperInvariant();
    }

    public static string DisplayName(string code, IReadOnlyCollection<Domain.Entities.AssetTypeDefinition>? definitions)
    {
        var def = definitions?.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));
        if (def is not null) return def.Name;
        return GoldCodes.IsGold(code) ? "Altın" : code;
    }

    public static string CurrencyOf(string code, IReadOnlyCollection<Domain.Entities.AssetTypeDefinition>? definitions)
    {
        var def = definitions?.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));
        if (def is not null) return def.Currency;
        return GoldCodes.IsGold(code) ? "TRY" : "TRY";
    }

    /// <summary>
    /// Bir birimin TL fiyatı. Önce tam kod (USD, GOLD, GOLD_CEYREK), sonra döviz kodunda
    /// "CURRENCY" gibi bir önek dener, altın için gram fiyatından çevirir.
    /// </summary>
    public static decimal? ResolveUnitPrice(string code, IReadOnlyDictionary<string, decimal> prices, string? currency)
    {
        if (prices.Count == 0) return null;

        decimal? Find(string key) => prices.TryGetValue(key, out var v) ? v : null;

        // 1) Tam kod (ör. GOLD_CEYREK veya USD) API'de birebir varsa kullan.
        var direct = Find(code);
        if (direct is not null) return direct;

        // 2) Altın türü: kendi fiyatı yoksa gram fiyatından gramajla çevir (GOLD_CEYREK = 1.75 gram).
        if (GoldCodes.GramsPerUnit.TryGetValue(code, out var grams))
        {
            var gramPrice = Find(GoldCodes.Gram);
            if (gramPrice is not null) return gramPrice.Value * grams;
        }

        // 3) Döviz birimi sembol/kod varyasyonu: "USD_..." gibi önek ya da cur kod eşleşmesi.
        if (code.Contains('_'))
        {
            var prefix = code[..code.IndexOf('_')];
            direct = Find(prefix);
            if (direct is not null) return direct;
        }

        if (!GoldCodes.IsGold(code))
        {
            var cur = (currency ?? "").Trim().ToUpperInvariant();
            if (cur.Length > 0 && cur != "TRY")
            {
                var alt = Find(cur);
                if (alt is not null) return alt;
            }
        }

        return null;
    }
}
