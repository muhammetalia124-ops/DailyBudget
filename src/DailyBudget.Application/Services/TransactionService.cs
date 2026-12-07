using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Domain.Entities;
using DailyBudget.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Application.Services;

public class TransactionService : ITransactionService
{
    private const string UncategorizedName = "Kategorisiz";

    private readonly IRepository<Transaction> _transactions;
    private readonly IRepository<Category> _categories;
    private readonly IClock _clock;
    private readonly IAppUnitOfWork _uow;

    public TransactionService(
        IRepository<Transaction> transactions,
        IRepository<Category> categories,
        IClock clock,
        IAppUnitOfWork uow)
    {
        _transactions = transactions;
        _categories = categories;
        _clock = clock;
        _uow = uow;
    }

    public Guid UserId { get; set; }

    public async Task<PagedResult<TransactionDto>> GetPagedAsync(TransactionFilter filter, CancellationToken ct = default)
    {
        var page = Math.Max(filter.Page, 1);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var query = BaseQuery().Where(t => t.UserId == UserId);

        if (filter.From.HasValue) query = query.Where(t => t.Date >= filter.From.Value);
        if (filter.To.HasValue) query = query.Where(t => t.Date <= filter.To.Value);
        if (filter.CategoryId.HasValue) query = query.Where(t => t.CategoryId == filter.CategoryId.Value);
        if (filter.Type.HasValue) query = query.Where(t => t.Type == filter.Type.Value);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLowerInvariant();
            query = query.Where(t => (t.Description != null && t.Description.ToLower().Contains(s))
                                   || (t.Category != null && t.Category.Name.ToLower().Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var totalPages = (int)Math.Ceiling(total / (double)pageSize);
        return new PagedResult<TransactionDto>(items.Select(Map).ToList(), total, page, pageSize, totalPages);
    }

    public async Task<TransactionDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await OwnedTracked(id).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Hareket bulunamadı.");
        return Map(entity);
    }

    public async Task<TransactionDto> CreateAsync(SaveTransactionRequest request, CancellationToken ct = default)
    {
        Validate(request);
        var entity = new Transaction
        {
            UserId = UserId,
            Amount = Round(request.Amount),
            Type = request.Type,
            Date = request.Date,
            Description = Validation.TrimTo(request.Description, 500),
            CategoryId = await ValidateCategoryAsync(request.CategoryId, ct)
        };
        await _transactions.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(entity.Id, ct);
    }

    public async Task<TransactionDto> UpdateAsync(Guid id, SaveTransactionRequest request, CancellationToken ct = default)
    {
        Validate(request);
        var entity = await OwnedTracked(id).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Hareket bulunamadı.");
        entity.Amount = Round(request.Amount);
        entity.Type = request.Type;
        entity.Date = request.Date;
        entity.Description = Validation.TrimTo(request.Description, 500);
        entity.CategoryId = await ValidateCategoryAsync(request.CategoryId, ct);
        _transactions.Update(entity);
        await _uow.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await OwnedTracked(id).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Hareket bulunamadı.");
        _transactions.Remove(entity);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<MonthlySummaryDto> GetMonthlySummaryAsync(int year, int month, CancellationToken ct = default)
    {
        if (month is < 1 or > 12) throw new AppException("Geçersiz ay.", 400, "validation");
        if (year is < 1900 or > 2200) throw new AppException("Geçersiz yıl.", 400, "validation");

        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1);

        var monthQuery = BaseQuery().Where(t => t.UserId == UserId && t.Date >= start && t.Date < end);
        var monthItems = await monthQuery.ToListAsync(ct);

        var income = monthItems.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
        var expense = monthItems.Where(t => t.Type == TransactionType.Expense).Sum(t => t.Amount);

        var expenseByCategory = BuildBreakdown(monthItems.Where(t => t.Type == TransactionType.Expense));
        var incomeByCategory = BuildBreakdown(monthItems.Where(t => t.Type == TransactionType.Income));

        var recent = await BaseQuery()
            .Where(t => t.UserId == UserId)
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.CreatedAt)
            .Take(5)
            .ToListAsync(ct);

        return new MonthlySummaryDto(year, month, income, expense, income - expense,
            expenseByCategory, incomeByCategory, recent.Select(Map).ToList());
    }

    private static IReadOnlyList<CategoryBreakdownItem> BuildBreakdown(IEnumerable<Transaction> items)
    {
        return items
            .GroupBy(t => t.CategoryId)
            .Select(g =>
            {
                var first = g.First();
                return new CategoryBreakdownItem(
                    g.Key,
                    first.Category?.Name ?? UncategorizedName,
                    g.Sum(x => x.Amount),
                    g.Count(),
                    first.Category?.Color,
                    first.Category?.Icon);
            })
            .OrderByDescending(x => x.Total)
            .ToList();
    }

    private IQueryable<Transaction> BaseQuery() =>
        _transactions.Query().Include(t => t.Category);

    private IQueryable<Transaction> OwnedTracked(Guid id) =>
        _transactions.QueryTracked().Include(t => t.Category)
            .Where(t => t.Id == id && t.UserId == UserId);

    private async Task<Guid?> ValidateCategoryAsync(Guid? categoryId, CancellationToken ct)
    {
        if (categoryId is null) return null;
        var exists = await _categories.Query()
            .AnyAsync(c => c.Id == categoryId.Value && c.UserId == UserId, ct);
        if (!exists) throw new AppException("Kategori bulunamadı.", 400, "validation");
        return categoryId;
    }

    private static void Validate(SaveTransactionRequest request)
    {
        if (request.Amount <= 0)
            throw new AppException("Tutar 0'dan büyük olmalıdır.", 400, "validation");
        if (request.Amount > 1_000_000_000m)
            throw new AppException("Tutar çok büyük.", 400, "validation");
        if (request.Type is not (TransactionType.Income or TransactionType.Expense))
            throw new AppException("Geçersiz hareket türü.", 400, "validation");
        if (request.Date == default(DateOnly))
            throw new AppException("Tarih zorunludur.", 400, "validation");
    }

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static TransactionDto Map(Transaction t) => new(
        t.Id, t.Amount, t.Type, t.Date, t.Description,
        t.CategoryId,
        t.Category?.Name ?? UncategorizedName,
        t.Category?.Color ?? "#94a3b8",
        t.Category?.Icon ?? "📁",
        t.CreatedAt);
}
