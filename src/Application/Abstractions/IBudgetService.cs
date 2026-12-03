using DailyBudget.Application.DTOs;

namespace DailyBudget.Application.Abstractions;

public sealed record AccountInput(string Name, string Kind, string CurrencyCode, decimal OpeningBalance, DateOnly OpeningDate, decimal? CreditLimit, int? StatementDay, int? PaymentDueDay);
public sealed record CategoryInput(string Name, string Kind);
public sealed record TransactionInput(Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount, string CurrencyCode, DateOnly OccurredOn, string? Note, string? AssetType, decimal? AssetQuantity, decimal? UnitPriceAtTransaction);
public sealed record BudgetInput(Guid CategoryId, string Period, decimal LimitAmount, string CurrencyCode, bool CarryUnusedLimit, DateOnly StartsOn);
public sealed record GoalInput(string Name, decimal TargetAmount, string CurrencyCode, DateOnly? TargetDate);
public sealed record GoalContributionInput(decimal Amount);
public sealed record RecurringInput(Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount, string CurrencyCode, string Frequency, bool RequiresApproval, DateOnly NextRunOn);
public sealed record TransferInput(Guid FromAccountId, Guid ToAccountId, decimal SentAmount, decimal ReceivedAmount, DateOnly OccurredOn, string? Note);
public sealed record TransferDto(TransactionDto Sent, TransactionDto Received);

public interface IBudgetService
{
    Task<IReadOnlyList<AccountDto>> GetAccountsAsync(Guid userId, CancellationToken cancellationToken);
    Task<AccountDto> CreateAccountAsync(Guid userId, AccountInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(Guid userId, CancellationToken cancellationToken);
    Task<CategoryDto> CreateCategoryAsync(Guid userId, CategoryInput input, CancellationToken cancellationToken);
    Task<CategoryDto> UpdateCategoryAsync(Guid userId, Guid categoryId, CategoryInput input, CancellationToken cancellationToken);
    Task DeleteCategoryAsync(Guid userId, Guid categoryId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TransactionDto>> GetTransactionsAsync(Guid userId, CancellationToken cancellationToken);
    Task<MonthlyReportDto> GetMonthlyReportAsync(
        Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<TransactionDto> CreateTransactionAsync(Guid userId, TransactionInput input, CancellationToken cancellationToken);
    Task<TransferDto> CreateTransferAsync(Guid userId, TransferInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<BudgetDto>> GetBudgetsAsync(Guid userId, CancellationToken cancellationToken);
    Task<BudgetDto> CreateBudgetAsync(Guid userId, BudgetInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<GoalDto>> GetGoalsAsync(Guid userId, CancellationToken cancellationToken);
    Task<GoalDto> CreateGoalAsync(Guid userId, GoalInput input, CancellationToken cancellationToken);
    Task<GoalDto> ContributeToGoalAsync(Guid userId, Guid goalId, GoalContributionInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecurringDto>> GetRecurringRulesAsync(Guid userId, CancellationToken cancellationToken);
    Task<RecurringDto> CreateRecurringRuleAsync(Guid userId, RecurringInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecurringOccurrenceDto>> GetPendingRecurringAsync(Guid userId, CancellationToken cancellationToken);
    Task ReviewRecurringOccurrenceAsync(Guid userId, Guid occurrenceId, bool approve, CancellationToken cancellationToken);
}
