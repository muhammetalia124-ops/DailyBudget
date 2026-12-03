namespace DailyBudget.Application.DTOs;

public sealed record AccountDto(
    Guid Id, string Name, string Kind, string CurrencyCode, decimal OpeningBalance,
    DateOnly OpeningDate, decimal? CreditLimit, int? StatementDay, int? PaymentDueDay);

public sealed record CategoryDto(Guid Id, string Name, string Kind, bool IsArchived);

public sealed record TransactionDto(
    Guid Id, Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount,
    string CurrencyCode, DateOnly OccurredOn, string? Note, string? AssetType,
    decimal? AssetQuantity, decimal? UnitPriceAtTransaction);

public sealed record BudgetDto(
    Guid Id, Guid CategoryId, string Period, decimal LimitAmount, string CurrencyCode,
    bool CarryUnusedLimit, DateOnly StartsOn, decimal SpentAmount, decimal EffectiveLimitAmount,
    decimal RemainingAmount);

public sealed record GoalDto(
    Guid Id, string Name, decimal TargetAmount, decimal SavedAmount, string CurrencyCode,
    DateOnly? TargetDate);

public sealed record RecurringDto(
    Guid Id, Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount,
    string CurrencyCode, string Frequency, bool RequiresApproval, DateOnly NextRunOn, bool IsActive);

public sealed record RecurringOccurrenceDto(
    Guid Id, Guid RuleId, string Title, decimal Amount, string CurrencyCode, DateOnly ScheduledOn, string Status);

public sealed record MonthlyReportTotalDto(string CurrencyCode, decimal Income, decimal Expense);
public sealed record MonthlyReportCategoryDto(
    Guid? CategoryId, string Category, string CurrencyCode, string Type, decimal Amount);
public sealed record MonthlyReportDto(
    IReadOnlyList<MonthlyReportTotalDto> Totals,
    IReadOnlyList<MonthlyReportCategoryDto> Categories);

public sealed record AdminUserDto(Guid Id, string Email, string? DisplayName, bool IsActive, DateTimeOffset CreatedAt);
public sealed record AdminSummaryDto(int UserCount, int ActiveUserCount, int AdminCount);
public sealed record AdminActionDto(Guid Id, Guid AdminId, string Action, string Target, DateTimeOffset CreatedAt);
public sealed record CategoryTemplateDto(Guid Id, string Name, string Kind, bool IsActive, int SortOrder);
