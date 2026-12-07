using DailyBudget.Application.DTOs.Transactions;

namespace DailyBudget.Application.Abstractions;

/// <summary>
/// Yalnızca misafir kullanıcı için örnek veriler. Hiçbir veritabanı yazımı yapmaz.
/// Gerçek bir kullanıcıya ya da yöneticiye bağlanmaz.
/// </summary>
public interface IGuestDataProvider
{
    Task<MonthlySummaryDto> GetSummaryAsync(int year, int month, CancellationToken ct = default);
    Task<PagedResult<TransactionDto>> GetTransactionsAsync(TransactionFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<DTOs.Categories.CategoryDto>> GetCategoriesAsync(CancellationToken ct = default);
    Task<DTOs.Assets.AssetsOverviewDto> GetAssetsAsync(CancellationToken ct = default);
}
