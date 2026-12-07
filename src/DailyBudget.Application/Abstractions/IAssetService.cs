using DailyBudget.Application.DTOs.Assets;

namespace DailyBudget.Application.Abstractions;

public interface IAssetService
{
    Task<AssetsOverviewDto> GetOverviewAsync(CancellationToken ct = default);
    Task<AssetDto> CreateAsync(SaveAssetRequest request, CancellationToken ct = default);
    Task<AssetDto> UpdateAsync(Guid id, SaveAssetRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
