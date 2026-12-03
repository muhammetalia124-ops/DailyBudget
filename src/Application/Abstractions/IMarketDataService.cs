using DailyBudget.Application.DTOs;

namespace DailyBudget.Application.Abstractions;

public interface IMarketDataService
{
    Task<MarketCatalogDto> GetCatalogAsync(CancellationToken cancellationToken);
    Task<MarketQuoteDto> GetQuoteAsync(string type, string item, string targetCurrency, CancellationToken cancellationToken);
    Task<bool> IsSupportedCurrencyAsync(string currencyCode, CancellationToken cancellationToken);
}
