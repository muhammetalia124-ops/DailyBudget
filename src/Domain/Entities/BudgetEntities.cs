namespace DailyBudget.Domain.Entities;

public sealed class FinancialAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string CurrencyCode { get; set; } = "TRY";
    public decimal OpeningBalance { get; set; }
    public DateOnly OpeningDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public decimal? CreditLimit { get; set; }
    public int? StatementDay { get; set; }
    public int? PaymentDueDay { get; set; }
    public bool IsArchived { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BudgetCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "expense";
    public bool IsArchived { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class FinancialTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? RelatedTransactionId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "TRY";
    public string? AssetType { get; set; }
    public decimal? AssetQuantity { get; set; }
    public decimal? UnitPriceAtTransaction { get; set; }
    public decimal? ExchangeRate { get; set; }
    public string? ExchangeCurrencyCode { get; set; }
    public DateTimeOffset? ExchangeRateAt { get; set; }
    public string? Note { get; set; }
    public DateOnly OccurredOn { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SpendingBudget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid CategoryId { get; set; }
    public string Period { get; set; } = "monthly";
    public decimal LimitAmount { get; set; }
    public string CurrencyCode { get; set; } = "TRY";
    public bool CarryUnusedLimit { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SavingsGoal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public decimal TargetAmount { get; set; }
    public decimal SavedAmount { get; set; }
    public string CurrencyCode { get; set; } = "TRY";
    public DateOnly? TargetDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RecurringRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CategoryId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "TRY";
    public string Frequency { get; set; } = "monthly";
    public bool RequiresApproval { get; set; }
    public DateOnly NextRunOn { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RecurringOccurrence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid RuleId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CategoryId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "TRY";
    public DateOnly ScheduledOn { get; set; }
    public string Status { get; set; } = "pending";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
}
