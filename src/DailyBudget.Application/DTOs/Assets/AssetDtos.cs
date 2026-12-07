namespace DailyBudget.Application.DTOs.Assets;

public record AssetTypeDto(string Code, string Name, string Currency, int SortOrder);

public record AssetDto(
    Guid Id,
    string AssetType,
    string AssetName,
    decimal Quantity,
    decimal PurchasePrice,
    DateOnly PurchaseDate,
    string? Note,
    decimal? CurrentUnitPrice,
    decimal CurrentTotalValue,
    decimal Cost,
    decimal ProfitLoss,
    decimal? ProfitLossPercent,
    bool PriceAvailable,
    string? PriceSource,
    DateTimeOffset? PriceFetchedAt);

public record AssetsOverviewDto(
    IReadOnlyList<AssetDto> Assets,
    decimal TotalCost,
    decimal TotalCurrentValue,
    decimal TotalProfitLoss,
    bool PricesAvailable,
    string? PriceMessage,
    DateTimeOffset? FetchedAt,
    IReadOnlyList<AssetTypeDto> Types);

public record SaveAssetRequest(
    string AssetType,
    decimal Quantity,
    decimal PurchasePrice,
    DateOnly PurchaseDate,
    string? Note);
