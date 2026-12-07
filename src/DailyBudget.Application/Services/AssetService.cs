using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs.Assets;
using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Application.Services;

public class AssetService : IAssetService
{
    private readonly IRepository<Asset> _assets;
    private readonly IAssetTypeDefinitionRepository _types;
    private readonly IExchangeRateService _rates;
    private readonly IClock _clock;
    private readonly IAppUnitOfWork _uow;

    public AssetService(
        IRepository<Asset> assets,
        IAssetTypeDefinitionRepository types,
        IExchangeRateService rates,
        IClock clock,
        IAppUnitOfWork uow)
    {
        _assets = assets;
        _types = types;
        _rates = rates;
        _clock = clock;
        _uow = uow;
    }

    public Guid UserId { get; set; }

    public async Task<AssetsOverviewDto> GetOverviewAsync(CancellationToken ct = default)
    {
        var assets = await _assets.Query()
            .Where(a => a.UserId == UserId)
            .OrderByDescending(a => a.PurchaseDate)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var definitions = await _types.Query().OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);

        ExchangeRateResult rates;
        try
        {
            rates = await _rates.GetRatesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            rates = ExchangeRateResult.Failure("Güncel kur alınamadı.", _clock.UtcNow);
        }

        var items = assets.Select(a => Map(a, definitions, rates)).ToList();
        var totalCost = items.Sum(i => i.Cost);
        var totalCurrent = items.Sum(i => i.CurrentTotalValue);
        var anyPrice = items.Any(i => i.PriceAvailable);

        var message = rates.Success ? null : (rates.Message ?? "Güncel kur alınamadı.");

        return new AssetsOverviewDto(
            items,
            TransactionService.Round(totalCost),
            TransactionService.Round(totalCurrent),
            TransactionService.Round(totalCurrent - totalCost),
            anyPrice,
            message,
            rates.Success ? rates.FetchedAt : null,
            definitions.Select(d => new AssetTypeDto(d.Code, d.Name, d.Currency, d.SortOrder)).ToList());
    }

    public async Task<AssetDto> CreateAsync(SaveAssetRequest request, CancellationToken ct = default)
    {
        var code = AssetPricing.NormalizeType(request.AssetType);
        await ValidateTypeAsync(code, ct);
        ValidateNumbers(request);

        var entity = new Asset
        {
            UserId = UserId,
            AssetType = code,
            Quantity = request.Quantity,
            PurchasePrice = TransactionService.Round(request.PurchasePrice),
            PurchaseDate = request.PurchaseDate,
            Note = Validation.TrimTo(request.Note, 250)
        };

        await _assets.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);

        var definitions = await _types.Query().ToListAsync(ct);
        ExchangeRateResult rates;
        try { rates = await _rates.GetRatesAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            rates = ExchangeRateResult.Failure("Güncel kur alınamadı.", _clock.UtcNow);
        }
        return Map(entity, definitions, rates);
    }

    public async Task<AssetDto> UpdateAsync(Guid id, SaveAssetRequest request, CancellationToken ct = default)
    {
        var code = AssetPricing.NormalizeType(request.AssetType);
        await ValidateTypeAsync(code, ct);
        ValidateNumbers(request);

        var entity = await _assets.QueryTracked()
            .Where(a => a.Id == id && a.UserId == UserId)
            .FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Birikim bulunamadı.");

        entity.AssetType = code;
        entity.Quantity = request.Quantity;
        entity.PurchasePrice = TransactionService.Round(request.PurchasePrice);
        entity.PurchaseDate = request.PurchaseDate;
        entity.Note = Validation.TrimTo(request.Note, 250);

        _assets.Update(entity);
        await _uow.SaveChangesAsync(ct);

        var definitions = await _types.Query().ToListAsync(ct);
        ExchangeRateResult rates;
        try { rates = await _rates.GetRatesAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            rates = ExchangeRateResult.Failure("Güncel kur alınamadı.", _clock.UtcNow);
        }
        return Map(entity, definitions, rates);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _assets.QueryTracked()
            .Where(a => a.Id == id && a.UserId == UserId)
            .FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Birikim bulunamadı.");
        _assets.Remove(entity);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task ValidateTypeAsync(string code, CancellationToken ct)
    {
        var exists = await _types.Query().AnyAsync(t => t.Code == code, ct);
        if (!exists) throw new AppException("Geçersiz birikim türü.", 400, "validation");
    }

    private static void ValidateNumbers(SaveAssetRequest request)
    {
        if (request.Quantity <= 0) throw new AppException("Miktar 0'dan büyük olmalıdır.", 400, "validation");
        if (request.PurchasePrice <= 0) throw new AppException("Alış fiyatı 0'dan büyük olmalıdır.", 400, "validation");
        if (request.PurchaseDate == default(DateOnly)) throw new AppException("Alış tarihi zorunludur.", 400, "validation");
    }

    public static AssetDto Map(Asset a, IReadOnlyCollection<AssetTypeDefinition> definitions, ExchangeRateResult rates)
    {
        var def = definitions.FirstOrDefault(d => d.Code == a.AssetType);
        var currency = def?.Currency ?? "TRY";
        var name = def?.Name ?? (Domain.Constants.GoldCodes.IsGold(a.AssetType) ? "Altın" : a.AssetType);

        var cost = TransactionService.Round(a.Quantity * a.PurchasePrice);
        var unit = AssetPricing.ResolveUnitPrice(a.AssetType, rates.Prices, currency);
        var available = unit is not null;
        var currentUnit = available ? unit!.Value : a.PurchasePrice;
        var currentTotal = TransactionService.Round(a.Quantity * currentUnit);
        var profit = TransactionService.Round(currentTotal - cost);
        var profitPercent = cost > 0 ? Math.Round(profit / cost * 100m, 2) : 0m;

        return new AssetDto(
            a.Id,
            a.AssetType,
            name,
            a.Quantity,
            a.PurchasePrice,
            a.PurchaseDate,
            a.Note,
            available ? TransactionService.Round(currentUnit) : null,
            currentTotal,
            cost,
            profit,
            profitPercent,
            available,
            available ? "Güncel fiyat" : "Alış fiyatı (güncel fiyat yok)",
            rates.Success ? rates.FetchedAt : null);
    }
}
