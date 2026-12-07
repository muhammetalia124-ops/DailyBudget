using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs.Categories;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

[ApiController]
[Route("api/categories")]
public class CategoriesController : BudgetControllerBase
{
    public CategoriesController(CurrentUserAccessor accessor, IUserScopeFactory scopeFactory, IGuestDataProvider guestData)
        : base(accessor, scopeFactory, guestData) { }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> List(CancellationToken ct)
    {
        EnsureReadable();
        if (IsGuest) return Ok(await GuestData.GetCategoriesAsync(ct));

        await using var scope = ScopeFactory.CreateForCurrentUser();
        return Ok(await scope.Categories.GetAllAsync(ct));
    }

    [HttpPost]
    public async Task<ActionResult<CategoryDto>> Create(SaveCategoryRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        return Ok(await scope.Categories.CreateAsync(request, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CategoryDto>> Update(Guid id, SaveCategoryRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        return Ok(await scope.Categories.UpdateAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        await scope.Categories.DeleteAsync(id, ct);
        return NoContent();
    }
}
