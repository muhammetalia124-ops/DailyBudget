using DailyBudget.Application.DTOs.Transactions;

namespace DailyBudget.Application.Abstractions;

/// <summary>
/// Bütçe hareketleri. Tüm sorgular dahili olarak UserId ile kısıtlanır;
/// kullanıcı kimliği dışarıdan parametre olarak alınmaz.
/// </summary>
public interface ITransactionService
{
    Task<PagedResult<TransactionDto>> GetPagedAsync(TransactionFilter filter, CancellationToken ct = default);
    Task<TransactionDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<TransactionDto> CreateAsync(SaveTransactionRequest request, CancellationToken ct = default);
    Task<TransactionDto> UpdateAsync(Guid id, SaveTransactionRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<MonthlySummaryDto> GetMonthlySummaryAsync(int year, int month, CancellationToken ct = default);
}
