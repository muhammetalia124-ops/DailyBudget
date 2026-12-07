using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs.Assets;
using DailyBudget.Application.DTOs.Transactions;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

/// <summary>Misafir modunda örnek panel verisi (salt okunur).</summary>
[ApiController]
[Route("api/guest")]
public class GuestController : ControllerBase
{
    private readonly CurrentUserAccessor _accessor;
    private readonly Application.Abstractions.IGuestDataProvider _guest;

    public GuestController(CurrentUserAccessor accessor, Application.Abstractions.IGuestDataProvider guest)
    {
        _accessor = accessor;
        _guest = guest;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<MonthlySummaryDto>> Summary([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        AccessGuard.RequireUserOrGuest(_accessor);
        return Ok(await _guest.GetSummaryAsync(year ?? DateTime.UtcNow.Year, month ?? DateTime.UtcNow.Month, ct));
    }

    [HttpGet("transactions")]
    public async Task<ActionResult<PagedResult<TransactionDto>>> Transactions(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? categoryId,
        [FromQuery] Domain.Enums.TransactionType? type, [FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        AccessGuard.RequireUserOrGuest(_accessor);
        return Ok(await _guest.GetTransactionsAsync(new TransactionFilter(from, to, categoryId, type, search, page, pageSize), ct));
    }

    [HttpGet("categories")]
    public async Task<ActionResult<IReadOnlyList<Application.DTOs.Categories.CategoryDto>>> Categories(CancellationToken ct)
    {
        AccessGuard.RequireUserOrGuest(_accessor);
        return Ok(await _guest.GetCategoriesAsync(ct));
    }

    [HttpGet("assets")]
    public async Task<ActionResult<AssetsOverviewDto>> Assets(CancellationToken ct)
    {
        AccessGuard.RequireUserOrGuest(_accessor);
        return Ok(await _guest.GetAssetsAsync(ct));
    }
}
