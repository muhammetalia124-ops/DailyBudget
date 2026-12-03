namespace DailyBudget.Application.DTOs;

public sealed record MarketOptionDto(string Key, string Name);
public sealed record MarketCatalogDto(IReadOnlyList<MarketOptionDto> Currencies, IReadOnlyList<MarketOptionDto> GoldTypes);
public sealed record MarketQuoteDto(
    string Type, string Item, decimal Amount, string CurrencyCode,
    DateTimeOffset RetrievedAt, bool IsStale, string? Detail);
