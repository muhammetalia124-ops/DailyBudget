using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs.Categories;
using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Application.Services;

public class CategoryService : ICategoryService
{
    private readonly IRepository<Category> _categories;
    private readonly IRepository<Transaction> _transactions;
    private readonly IAppUnitOfWork _uow;

    public CategoryService(
        IRepository<Category> categories,
        IRepository<Transaction> transactions,
        IAppUnitOfWork uow)
    {
        _categories = categories;
        _transactions = transactions;
        _uow = uow;
    }

    public Guid UserId { get; set; }

    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct = default)
    {
        var list = await _categories.Query()
            .Where(c => c.UserId == UserId)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        var counts = await _transactions.Query()
            .Where(t => t.UserId == UserId && t.CategoryId != null)
            .GroupBy(t => t.CategoryId!.Value)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var countMap = counts.ToDictionary(x => x.CategoryId, x => x.Count);
        return list.Select(c => Map(c, countMap.TryGetValue(c.Id, out var n) ? n : 0)).ToList();
    }

    public async Task<CategoryDto> CreateAsync(SaveCategoryRequest request, CancellationToken ct = default)
    {
        var name = Validation.RequireCategoryName(request.Name);
        await EnsureNameUniqueAsync(name, null, ct);

        var maxOrder = await _categories.Query()
            .Where(c => c.UserId == UserId)
            .Select(c => (int?)c.SortOrder)
            .MaxAsync(ct) ?? 0;

        var entity = new Category
        {
            UserId = UserId,
            Name = name,
            Color = Validation.NormalizeColor(request.Color),
            Icon = Validation.TrimTo(request.Icon, 8),
            SortOrder = maxOrder + 1
        };
        await _categories.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        return Map(entity, 0);
    }

    public async Task<CategoryDto> UpdateAsync(Guid id, SaveCategoryRequest request, CancellationToken ct = default)
    {
        var entity = await _categories.QueryTracked()
            .Where(c => c.Id == id && c.UserId == UserId)
            .FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Kategori bulunamadı.");

        var name = Validation.RequireCategoryName(request.Name);
        await EnsureNameUniqueAsync(name, id, ct);

        entity.Name = name;
        entity.Color = Validation.NormalizeColor(request.Color);
        entity.Icon = Validation.TrimTo(request.Icon, 8);
        _categories.Update(entity);
        await _uow.SaveChangesAsync(ct);

        var count = await _transactions.Query().CountAsync(t => t.UserId == UserId && t.CategoryId == id, ct);
        return Map(entity, count);
    }

    /// <summary>Kategori silinir; hareketler silinmez, "Kategorisiz" olarak kalır.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _categories.QueryTracked()
            .Where(c => c.Id == id && c.UserId == UserId)
            .FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("Kategori bulunamadı.");

        var affected = await _transactions.QueryTracked()
            .Where(t => t.UserId == UserId && t.CategoryId == id)
            .ToListAsync(ct);
        foreach (var t in affected) t.CategoryId = null;

        _categories.Remove(entity);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task EnsureNameUniqueAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lowered = name.ToLowerInvariant();
        var exists = await _categories.Query().AnyAsync(c =>
            c.UserId == UserId &&
            c.Name.ToLower() == lowered &&
            (exceptId == null || c.Id != exceptId), ct);
        if (exists) throw new AppException("Bu isimde bir kategori zaten var.", 400, "validation");
    }

    public static CategoryDto Map(Category c, int count) => new(c.Id, c.Name, c.Color, c.Icon, c.SortOrder, count);
}
