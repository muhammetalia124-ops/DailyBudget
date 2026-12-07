using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.DTOs.Transactions;

public record TransactionDto(
    Guid Id,
    decimal Amount,
    TransactionType Type,
    DateOnly Date,
    string? Description,
    Guid? CategoryId,
    string? CategoryName,
    string? CategoryColor,
    string? CategoryIcon,
    DateTimeOffset CreatedAt);

public record SaveTransactionRequest(
    decimal Amount,
    TransactionType Type,
    DateOnly Date,
    string? Description,
    Guid? CategoryId);

public record TransactionFilter(
    DateOnly? From,
    DateOnly? To,
    Guid? CategoryId,
    TransactionType? Type,
    string? Search,
    int Page = 1,
    int PageSize = 20);

public record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize, int TotalPages);

public record CategoryBreakdownItem(Guid? CategoryId, string Name, decimal Total, int Count, string? Color, string? Icon);

public record MonthlySummaryDto(
    int Year,
    int Month,
    decimal TotalIncome,
    decimal TotalExpense,
    decimal Balance,
    IReadOnlyList<CategoryBreakdownItem> ExpenseByCategory,
    IReadOnlyList<CategoryBreakdownItem> IncomeByCategory,
    IReadOnlyList<TransactionDto> RecentTransactions);
