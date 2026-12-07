namespace DailyBudget.Application.Abstractions;

/// <summary>
/// Güncel altın/döviz fiyatları. API'den gelen cevabı okuyan tek yer bunun
/// Infrastructure karşılığıdır (ExchangeRateService). Birim fiyatlar 1 birim
/// için TL cinsindendir (ör. 1 gram altın, 1 USD).
/// </summary>
public interface IExchangeRateService
{
    Task<ExchangeRateResult> GetRatesAsync(CancellationToken ct = default);
}

public record ExchangeRateResult(
    bool Success,
    IReadOnlyDictionary<string, decimal> Prices,
    string? Message,
    DateTimeOffset FetchedAt,
    bool FromCache)
{
    public static ExchangeRateResult Failure(string message, DateTimeOffset at) =>
        new(false, new Dictionary<string, decimal>(), message, at, false);
}
