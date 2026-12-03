using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Application.Exceptions;
using DailyBudget.Domain.Entities;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Infrastructure.Services;

public sealed class BudgetService(UserDbContext db, IMarketDataService marketData) : IBudgetService
{
    public async Task<IReadOnlyList<AccountDto>> GetAccountsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.FinancialAccounts
            .Where(x => x.UserId == userId && !x.IsArchived)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new AccountDto(x.Id, x.Name, x.Kind, x.CurrencyCode, x.OpeningBalance,
                x.OpeningDate, x.CreditLimit, x.StatementDay, x.PaymentDueDay))
            .ToListAsync(cancellationToken);

    public async Task<AccountDto> CreateAccountAsync(Guid userId, AccountInput input, CancellationToken cancellationToken)
    {
        ValidateName(input.Name, 100);
        if (input.OpeningBalance < 0)
        {
            throw Invalid("invalid_balance", "Açılış bakiyesi sıfır veya daha büyük olmalı.");
        }

        var kind = input.Kind.Trim().ToLowerInvariant();
        if (kind is not ("cash" or "bank" or "savings" or "credit-card" or "custom"))
        {
            throw Invalid("invalid_account_type", "Geçerli bir hesap türü seç.");
        }

        await ValidateCurrencyAsync(input.CurrencyCode, cancellationToken);
        if (kind == "credit-card" &&
            (input.CreditLimit is null or <= 0 || input.StatementDay is < 1 or > 31 || input.PaymentDueDay is < 1 or > 31))
        {
            throw Invalid("invalid_card_settings", "Kredi kartı için limit, kesim günü ve son ödeme günü gir.");
        }

        var account = new FinancialAccount
        {
            UserId = userId,
            Name = input.Name.Trim(),
            Kind = kind,
            CurrencyCode = input.CurrencyCode.Trim().ToUpperInvariant(),
            OpeningBalance = input.OpeningBalance,
            OpeningDate = input.OpeningDate,
            CreditLimit = input.CreditLimit,
            StatementDay = input.StatementDay,
            PaymentDueDay = input.PaymentDueDay
        };
        db.FinancialAccounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(account);
    }

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Categories
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.IsArchived).ThenBy(x => x.Name)
            .Select(x => new CategoryDto(x.Id, x.Name, x.Kind, x.IsArchived))
            .ToListAsync(cancellationToken);

    public async Task<CategoryDto> CreateCategoryAsync(Guid userId, CategoryInput input, CancellationToken cancellationToken)
    {
        ValidateName(input.Name, 80);
        var kind = input.Kind.Trim().ToLowerInvariant();
        if (kind is not ("income" or "expense"))
        {
            throw Invalid("invalid_category_type", "Kategori türü gelir veya gider olmalı.");
        }

        var name = input.Name.Trim();
        var exists = await db.Categories.AnyAsync(
            x => x.UserId == userId && x.Name.ToLower() == name.ToLower(), cancellationToken);
        if (exists)
        {
            throw new AppException(409, "category_exists", "Bu kategori zaten var.");
        }

        var category = new BudgetCategory { UserId = userId, Name = name, Kind = kind };
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return new CategoryDto(category.Id, category.Name, category.Kind, category.IsArchived);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(
        Guid userId,
        Guid categoryId,
        CategoryInput input,
        CancellationToken cancellationToken)
    {
        ValidateName(input.Name, 80);
        var category = await db.Categories.SingleOrDefaultAsync(
            x => x.Id == categoryId && x.UserId == userId && !x.IsArchived, cancellationToken);
        if (category is null)
        {
            throw new AppException(404, "category_not_found", "Kategori bulunamadı.");
        }

        var kind = input.Kind.Trim().ToLowerInvariant();
        if (kind is not ("income" or "expense"))
        {
            throw Invalid("invalid_category_type", "Kategori türü gelir veya gider olmalı.");
        }
        var name = input.Name.Trim();
        if (await db.Categories.AnyAsync(
                x => x.UserId == userId && x.Id != categoryId && !x.IsArchived &&
                     x.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new AppException(409, "category_exists", "Bu kategori zaten var.");
        }

        category.Name = name;
        category.Kind = kind;
        await db.SaveChangesAsync(cancellationToken);
        return new CategoryDto(category.Id, category.Name, category.Kind, category.IsArchived);
    }

    public async Task DeleteCategoryAsync(Guid userId, Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await db.Categories.SingleOrDefaultAsync(
            x => x.Id == categoryId && x.UserId == userId, cancellationToken);
        if (category is null)
        {
            throw new AppException(404, "category_not_found", "Kategori bulunamadı.");
        }

        category.IsArchived = true;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TransactionDto>> GetTransactionsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Transactions.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.OccurredOn).ThenByDescending(x => x.CreatedAt)
            .Select(x => ToDto(x))
            .ToListAsync(cancellationToken);

    public async Task<MonthlyReportDto> GetMonthlyReportAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        var groups = await db.Transactions.AsNoTracking()
            .Where(x => x.UserId == userId && x.OccurredOn >= from && x.OccurredOn < to &&
                        (x.Type == "income" || x.Type == "expense"))
            .GroupBy(x => new { x.CurrencyCode, x.Type, x.CategoryId })
            .Select(group => new
            {
                group.Key.CurrencyCode,
                group.Key.Type,
                group.Key.CategoryId,
                Amount = group.Sum(x => x.Amount),
                MostRecentOn = group.Max(x => x.OccurredOn),
                MostRecentCreatedAt = group.Max(x => x.CreatedAt)
            })
            .OrderByDescending(x => x.MostRecentOn)
            .ThenByDescending(x => x.MostRecentCreatedAt)
            .ToListAsync(cancellationToken);

        var categoryIds = groups
            .Where(x => x.CategoryId.HasValue)
            .Select(x => x.CategoryId!.Value)
            .Distinct()
            .ToArray();
        var categoryNames = categoryIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Categories.AsNoTracking()
                .Where(x => x.UserId == userId && categoryIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var totals = groups
            .GroupBy(x => x.CurrencyCode)
            .Select(group => new MonthlyReportTotalDto(
                group.Key,
                group.Where(x => x.Type == "income").Sum(x => x.Amount),
                group.Where(x => x.Type == "expense").Sum(x => x.Amount)))
            .ToArray();
        var categories = groups
            .Where(x => x.CategoryId.HasValue)
            .Select(x => new MonthlyReportCategoryDto(
                x.CategoryId,
                categoryNames.TryGetValue(x.CategoryId!.Value, out var name) ? name : "Arşivlenmiş kategori",
                x.CurrencyCode,
                x.Type,
                x.Amount))
            .ToArray();

        return new MonthlyReportDto(totals, categories);
    }

    public async Task<TransactionDto> CreateTransactionAsync(Guid userId, TransactionInput input, CancellationToken cancellationToken)
    {
        ValidateName(input.Title, 120);
        if (input.Amount <= 0)
        {
            throw Invalid("invalid_amount", "Tutar sıfırdan büyük olmalı.");
        }

        var type = input.Type.Trim().ToLowerInvariant();
        if (type is not ("income" or "expense" or "asset_purchase" or "asset_sale" or "card_payment"))
        {
            throw Invalid("invalid_transaction_type", "Geçerli bir hareket türü seç.");
        }

        await ValidateCurrencyAsync(input.CurrencyCode, cancellationToken);
        var account = await ValidateAccountAsync(userId, input.AccountId, cancellationToken);
        if (account is not null &&
            !string.Equals(account.CurrencyCode, input.CurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid("account_currency_mismatch", "Hareketin para birimi hesapla aynı olmalı.");
        }

        var requiredCategoryKind = type is "income" or "asset_sale" ? "income" : "expense";
        var category = await ValidateCategoryAsync(userId, input.CategoryId, cancellationToken, allowArchived: false);
        if (type is "income" or "expense" && category is null)
        {
            throw Invalid("category_required", "Gelir veya gider için kategori seç.");
        }
        if (category is not null && type is "income" or "expense" &&
            !string.Equals(category.Kind, requiredCategoryKind, StringComparison.Ordinal))
        {
            throw Invalid("category_type_mismatch", "Seçilen kategori hareket türüyle uyuşmuyor.");
        }

        var isAsset = type is "asset_purchase" or "asset_sale";
        if (isAsset && (string.IsNullOrWhiteSpace(input.AssetType) || input.AssetQuantity is null or <= 0))
        {
            throw Invalid("asset_details_required", "Varlık türünü ve miktarını gir.");
        }

        var transaction = new FinancialTransaction
        {
            UserId = userId,
            AccountId = input.AccountId,
            CategoryId = input.CategoryId,
            Type = type,
            Title = input.Title.Trim(),
            Amount = input.Amount,
            CurrencyCode = input.CurrencyCode.Trim().ToUpperInvariant(),
            OccurredOn = input.OccurredOn,
            Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
            AssetType = isAsset ? input.AssetType!.Trim() : null,
            AssetQuantity = isAsset ? input.AssetQuantity : null,
            UnitPriceAtTransaction = isAsset
                ? input.UnitPriceAtTransaction ?? input.Amount / input.AssetQuantity!.Value
                : null
        };
        db.Transactions.Add(transaction);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(transaction);
    }

    public async Task<TransferDto> CreateTransferAsync(Guid userId, TransferInput input, CancellationToken cancellationToken)
    {
        if (input.FromAccountId == input.ToAccountId || input.SentAmount <= 0 || input.ReceivedAmount <= 0)
        {
            throw Invalid("invalid_transfer", "Farklı hesaplar arasında sıfırdan büyük tutarla aktarım yap.");
        }

        var accountIds = await db.FinancialAccounts
            .Where(x => x.UserId == userId && !x.IsArchived &&
                        (x.Id == input.FromAccountId || x.Id == input.ToAccountId))
            .Select(x => new { x.Id, x.CurrencyCode })
            .ToListAsync(cancellationToken);
        var from = accountIds.SingleOrDefault(x => x.Id == input.FromAccountId);
        var to = accountIds.SingleOrDefault(x => x.Id == input.ToAccountId);
        if (from is null || to is null)
        {
            throw new AppException(404, "account_not_found", "Hesap bulunamadı.");
        }

        var sent = new FinancialTransaction
        {
            UserId = userId,
            AccountId = from.Id,
            RelatedTransactionId = Guid.NewGuid(),
            Type = "transfer",
            Title = "Hesap aktarımı",
            Amount = input.SentAmount,
            CurrencyCode = from.CurrencyCode,
            OccurredOn = input.OccurredOn,
            Note = input.Note?.Trim()
        };
        var received = new FinancialTransaction
        {
            UserId = userId,
            AccountId = to.Id,
            RelatedTransactionId = sent.RelatedTransactionId,
            Type = "transfer",
            Title = "Hesap aktarımı",
            Amount = input.ReceivedAmount,
            CurrencyCode = to.CurrencyCode,
            OccurredOn = input.OccurredOn,
            Note = input.Note?.Trim()
        };
        if (!string.Equals(from.CurrencyCode, to.CurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            sent.ExchangeCurrencyCode = to.CurrencyCode;
            sent.ExchangeRate = input.ReceivedAmount / input.SentAmount;
            sent.ExchangeRateAt = DateTimeOffset.UtcNow;
        }

        db.Transactions.AddRange(sent, received);
        await db.SaveChangesAsync(cancellationToken);
        return new TransferDto(ToDto(sent), ToDto(received));
    }

    public async Task<IReadOnlyList<BudgetDto>> GetBudgetsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var budgets = await db.Budgets.AsNoTracking().Where(x => x.UserId == userId)
            .OrderBy(x => x.StartsOn).ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var results = new List<BudgetDto>(budgets.Count);
        if (budgets.Count == 0)
        {
            return results;
        }

        var categoryIds = budgets.Select(x => x.CategoryId).Distinct().ToArray();
        var currencyCodes = budgets.Select(x => x.CurrencyCode).Distinct().ToArray();
        var earliestStart = budgets.Min(x => x.StartsOn);
        var transactions = await db.Transactions.AsNoTracking()
            .Where(x => x.UserId == userId && x.Type == "expense" &&
                        x.OccurredOn >= earliestStart && x.OccurredOn <= today &&
                        x.CategoryId.HasValue && categoryIds.Contains(x.CategoryId.Value) &&
                        currencyCodes.Contains(x.CurrencyCode))
            .Select(x => new { CategoryId = x.CategoryId!.Value, x.CurrencyCode, x.OccurredOn, x.Amount })
            .ToListAsync(cancellationToken);
        var spendingByPeriod =
            new Dictionary<(Guid CategoryId, string CurrencyCode, string Period, DateOnly PeriodStart), decimal>();
        foreach (var item in transactions)
        {
            AddPeriodSpending(spendingByPeriod, item.CategoryId, item.CurrencyCode, item.OccurredOn, "weekly", item.Amount);
            AddPeriodSpending(spendingByPeriod, item.CategoryId, item.CurrencyCode, item.OccurredOn, "monthly", item.Amount);
        }

        foreach (var budget in budgets)
        {
            var currentStart = PeriodStart(today, budget.Period);
            if (currentStart < budget.StartsOn) currentStart = budget.StartsOn;

            var carry = 0m;
            var periodStart = budget.StartsOn;
            while (periodStart < currentStart)
            {
                spendingByPeriod.TryGetValue(
                    (budget.CategoryId, budget.CurrencyCode, budget.Period, periodStart), out var spentInPeriod);
                carry = budget.CarryUnusedLimit
                    ? Math.Max(0m, budget.LimitAmount + carry - spentInPeriod)
                    : 0m;
                periodStart = NextPeriod(periodStart, budget.Period);
            }

            spendingByPeriod.TryGetValue(
                (budget.CategoryId, budget.CurrencyCode, budget.Period, currentStart), out var spent);
            var effectiveLimit = budget.LimitAmount + carry;
            results.Add(new BudgetDto(budget.Id, budget.CategoryId, budget.Period, budget.LimitAmount,
                budget.CurrencyCode, budget.CarryUnusedLimit, budget.StartsOn, spent, effectiveLimit,
                Math.Max(0m, effectiveLimit - spent)));
        }

        return results;
    }

    public async Task<BudgetDto> CreateBudgetAsync(Guid userId, BudgetInput input, CancellationToken cancellationToken)
    {
        if (input.LimitAmount <= 0)
        {
            throw Invalid("invalid_budget_limit", "Bütçe sınırı sıfırdan büyük olmalı.");
        }

        var period = input.Period.Trim().ToLowerInvariant();
        if (period is not ("weekly" or "monthly"))
        {
            throw Invalid("invalid_budget_period", "Bütçe dönemi haftalık veya aylık olmalı.");
        }
        if (period == "weekly" && input.StartsOn.DayOfWeek != DayOfWeek.Monday ||
            period == "monthly" && input.StartsOn.Day != 1)
        {
            throw Invalid("invalid_budget_start", "Haftalık bütçe pazartesi, aylık bütçe ayın ilk günü başlamalı.");
        }

        await ValidateCurrencyAsync(input.CurrencyCode, cancellationToken);
        var category = await ValidateCategoryAsync(userId, input.CategoryId, cancellationToken, allowArchived: false);
        if (category is null || category.Kind != "expense")
        {
            throw Invalid("expense_category_required", "Bütçe için gider kategorisi seç.");
        }
        var exists = await db.Budgets.AnyAsync(
            x => x.UserId == userId && x.CategoryId == input.CategoryId &&
                 x.Period == period,
            cancellationToken);
        if (exists)
        {
            throw new AppException(409, "budget_exists", "Bu kategori ve dönem için bütçe zaten var.");
        }

        var budget = new SpendingBudget
        {
            UserId = userId,
            CategoryId = input.CategoryId,
            Period = period,
            LimitAmount = input.LimitAmount,
            CurrencyCode = input.CurrencyCode.Trim().ToUpperInvariant(),
            CarryUnusedLimit = input.CarryUnusedLimit,
            StartsOn = input.StartsOn
        };
        db.Budgets.Add(budget);
        await db.SaveChangesAsync(cancellationToken);
        return new BudgetDto(budget.Id, budget.CategoryId, budget.Period, budget.LimitAmount,
            budget.CurrencyCode, budget.CarryUnusedLimit, budget.StartsOn, 0m, budget.LimitAmount, budget.LimitAmount);
    }

    public async Task<IReadOnlyList<GoalDto>> GetGoalsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Goals.Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new GoalDto(x.Id, x.Name, x.TargetAmount, x.SavedAmount, x.CurrencyCode, x.TargetDate))
            .ToListAsync(cancellationToken);

    public async Task<GoalDto> CreateGoalAsync(Guid userId, GoalInput input, CancellationToken cancellationToken)
    {
        ValidateName(input.Name, 120);
        if (input.TargetAmount <= 0)
        {
            throw Invalid("invalid_goal_target", "Hedef tutarı sıfırdan büyük olmalı.");
        }
        await ValidateCurrencyAsync(input.CurrencyCode, cancellationToken);
        var goal = new SavingsGoal
        {
            UserId = userId,
            Name = input.Name.Trim(),
            TargetAmount = input.TargetAmount,
            CurrencyCode = input.CurrencyCode.Trim().ToUpperInvariant(),
            TargetDate = input.TargetDate
        };
        db.Goals.Add(goal);
        await db.SaveChangesAsync(cancellationToken);
        return new GoalDto(goal.Id, goal.Name, goal.TargetAmount, goal.SavedAmount, goal.CurrencyCode, goal.TargetDate);
    }

    public async Task<GoalDto> ContributeToGoalAsync(
        Guid userId,
        Guid goalId,
        GoalContributionInput input,
        CancellationToken cancellationToken)
    {
        if (input.Amount <= 0)
        {
            throw Invalid("invalid_contribution", "Birikim tutarı sıfırdan büyük olmalı.");
        }

        var goal = await db.Goals.SingleOrDefaultAsync(x => x.Id == goalId && x.UserId == userId, cancellationToken);
        if (goal is null)
        {
            throw new AppException(404, "goal_not_found", "Hedef bulunamadı.");
        }

        goal.SavedAmount += input.Amount;
        await db.SaveChangesAsync(cancellationToken);
        return new GoalDto(goal.Id, goal.Name, goal.TargetAmount, goal.SavedAmount, goal.CurrencyCode, goal.TargetDate);
    }

    public async Task<IReadOnlyList<RecurringDto>> GetRecurringRulesAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.RecurringRules.Where(x => x.UserId == userId)
            .OrderBy(x => x.NextRunOn)
            .Select(x => new RecurringDto(x.Id, x.AccountId, x.CategoryId, x.Type, x.Title, x.Amount,
                x.CurrencyCode, x.Frequency, x.RequiresApproval, x.NextRunOn, x.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<RecurringDto> CreateRecurringRuleAsync(
        Guid userId,
        RecurringInput input,
        CancellationToken cancellationToken)
    {
        ValidateName(input.Title, 120);
        var type = input.Type.Trim().ToLowerInvariant();
        var frequency = input.Frequency.Trim().ToLowerInvariant();
        if (type is not ("income" or "expense") || frequency is not ("weekly" or "monthly") || input.Amount <= 0)
        {
            throw Invalid("invalid_recurring_rule", "Düzenli gelir veya gider için geçerli tutar ve dönem gir.");
        }
        await ValidateCurrencyAsync(input.CurrencyCode, cancellationToken);
        await ValidateAccountAsync(userId, input.AccountId, cancellationToken);
        var category = await ValidateCategoryAsync(userId, input.CategoryId, cancellationToken, allowArchived: false);
        if (category is not null && category.Kind != type)
        {
            throw Invalid("category_type_mismatch", "Seçilen kategori hareket türüyle uyuşmuyor.");
        }

        var rule = new RecurringRule
        {
            UserId = userId,
            AccountId = input.AccountId,
            CategoryId = input.CategoryId,
            Type = type,
            Title = input.Title.Trim(),
            Amount = input.Amount,
            CurrencyCode = input.CurrencyCode.Trim().ToUpperInvariant(),
            Frequency = frequency,
            RequiresApproval = input.RequiresApproval,
            NextRunOn = input.NextRunOn
        };
        db.RecurringRules.Add(rule);
        await db.SaveChangesAsync(cancellationToken);
        return new RecurringDto(rule.Id, rule.AccountId, rule.CategoryId, rule.Type, rule.Title, rule.Amount,
            rule.CurrencyCode, rule.Frequency, rule.RequiresApproval, rule.NextRunOn, rule.IsActive);
    }

    public async Task<IReadOnlyList<RecurringOccurrenceDto>> GetPendingRecurringAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await db.RecurringOccurrences.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == "pending")
            .OrderBy(x => x.ScheduledOn)
            .Select(x => new RecurringOccurrenceDto(x.Id, x.RuleId, x.Title, x.Amount,
                x.CurrencyCode, x.ScheduledOn, x.Status))
            .ToListAsync(cancellationToken);

    public async Task ReviewRecurringOccurrenceAsync(
        Guid userId,
        Guid occurrenceId,
        bool approve,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var occurrence = await db.RecurringOccurrences.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == occurrenceId && x.UserId == userId && x.Status == "pending", cancellationToken);
        if (occurrence is null)
        {
            throw new AppException(404, "pending_occurrence_not_found", "Bekleyen kayıt bulunamadı.");
        }

        var newStatus = approve ? "posted" : "rejected";
        var updated = await db.RecurringOccurrences
            .Where(x => x.Id == occurrenceId && x.UserId == userId && x.Status == "pending")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, newStatus)
                .SetProperty(x => x.ReviewedAt, DateTimeOffset.UtcNow), cancellationToken);
        if (updated == 0)
        {
            throw new AppException(409, "occurrence_already_reviewed", "Bu kayıt daha önce incelendi.");
        }

        if (approve)
        {
            db.Transactions.Add(new FinancialTransaction
            {
                UserId = userId,
                AccountId = occurrence.AccountId,
                CategoryId = occurrence.CategoryId,
                Type = occurrence.Type,
                Title = occurrence.Title,
                Amount = occurrence.Amount,
                CurrencyCode = occurrence.CurrencyCode,
                OccurredOn = occurrence.ScheduledOn
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ValidateCurrencyAsync(string currencyCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currencyCode) ||
            !await marketData.IsSupportedCurrencyAsync(currencyCode.Trim(), cancellationToken))
        {
            throw Invalid("unsupported_currency", "Seçilen para birimi desteklenmiyor.");
        }
    }

    private async Task<FinancialAccount?> ValidateAccountAsync(Guid userId, Guid? accountId, CancellationToken cancellationToken)
    {
        if (accountId is null)
        {
            return null;
        }

        return await db.FinancialAccounts.SingleOrDefaultAsync(
                   x => x.Id == accountId && x.UserId == userId && !x.IsArchived, cancellationToken)
               ?? throw new AppException(404, "account_not_found", "Hesap bulunamadı.");
    }

    private async Task<BudgetCategory?> ValidateCategoryAsync(
        Guid userId,
        Guid? categoryId,
        CancellationToken cancellationToken,
        bool allowArchived)
    {
        if (categoryId is null)
        {
            return null;
        }

        return await db.Categories.SingleOrDefaultAsync(
                   x => x.Id == categoryId && x.UserId == userId &&
                        (allowArchived || !x.IsArchived), cancellationToken)
               ?? throw new AppException(404, "category_not_found", "Kategori bulunamadı.");
    }

    private static void ValidateName(string name, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > maximumLength)
        {
            throw Invalid("invalid_name", "Ad alanını kontrol et.");
        }
    }

    private static DateOnly PeriodStart(DateOnly date, string period) =>
        period == "weekly"
            ? date.AddDays(-(((int)date.DayOfWeek + 6) % 7))
            : new DateOnly(date.Year, date.Month, 1);

    private static DateOnly NextPeriod(DateOnly date, string period) =>
        period == "weekly" ? date.AddDays(7) : date.AddMonths(1);

    private static void AddPeriodSpending(
        Dictionary<(Guid CategoryId, string CurrencyCode, string Period, DateOnly PeriodStart), decimal> spending,
        Guid categoryId,
        string currencyCode,
        DateOnly occurredOn,
        string period,
        decimal amount)
    {
        var key = (categoryId, currencyCode, period, PeriodStart(occurredOn, period));
        spending.TryGetValue(key, out var current);
        spending[key] = current + amount;
    }

    private static AccountDto ToDto(FinancialAccount account) =>
        new(account.Id, account.Name, account.Kind, account.CurrencyCode, account.OpeningBalance,
            account.OpeningDate, account.CreditLimit, account.StatementDay, account.PaymentDueDay);

    private static TransactionDto ToDto(FinancialTransaction transaction) =>
        new(transaction.Id, transaction.AccountId, transaction.CategoryId, transaction.Type, transaction.Title,
            transaction.Amount, transaction.CurrencyCode, transaction.OccurredOn, transaction.Note,
            transaction.AssetType, transaction.AssetQuantity, transaction.UnitPriceAtTransaction);

    private static AppException Invalid(string code, string message) => new(400, code, message);
}
