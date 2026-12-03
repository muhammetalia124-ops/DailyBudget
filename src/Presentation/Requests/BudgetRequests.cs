namespace DailyBudget.Presentation.Requests;

public sealed record AccountRequest(
    string Name, string Kind, string CurrencyCode, decimal OpeningBalance, DateOnly OpeningDate,
    decimal? CreditLimit, int? StatementDay, int? PaymentDueDay);

public sealed record CategoryRequest(string Name, string Kind);

public sealed record TransactionRequest(
    Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount,
    string CurrencyCode, DateOnly OccurredOn, string? Note, string? AssetType,
    decimal? AssetQuantity, decimal? UnitPriceAtTransaction);

public sealed record TransferRequest(
    Guid FromAccountId, Guid ToAccountId, decimal SentAmount, decimal ReceivedAmount,
    DateOnly OccurredOn, string? Note);

public sealed record BudgetRequest(
    Guid CategoryId, string Period, decimal LimitAmount, string CurrencyCode,
    bool CarryUnusedLimit, DateOnly StartsOn);

public sealed record GoalRequest(string Name, decimal TargetAmount, string CurrencyCode, DateOnly? TargetDate);
public sealed record GoalContributionRequest(decimal Amount);
public sealed record RecurringRequest(
    Guid? AccountId, Guid? CategoryId, string Type, string Title, decimal Amount,
    string CurrencyCode, string Frequency, bool RequiresApproval, DateOnly NextRunOn);
