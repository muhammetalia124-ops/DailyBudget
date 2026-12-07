using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs.Assets;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

[ApiController]
[Route("api/assets")]
public class AssetsController : BudgetControllerBase
{
    public AssetsController(CurrentUserAccessor accessor, IUserScopeFactory scopeFactory, IGuestDataProvider guestData)
        : base(accessor, scopeFactory, guestData) { }

    [HttpGet]
    public async Task<ActionResult<AssetsOverviewDto>> Overview(CancellationToken ct)
    {
        EnsureReadable();
        // Misafirde güncel kur API'si çağrılmaz; örnek kurlar gösterilir.
        if (IsGuest) return Ok(await GuestData.GetAssetsAsync(ct));

        await using var scope = ScopeFactory.CreateForCurrentUser();
        return Ok(await scope.Assets.GetOverviewAsync(ct));
    }

    [HttpPost]
    public async Task<ActionResult<AssetDto>> Create(SaveAssetRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        return Ok(await scope.Assets.CreateAsync(request, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AssetDto>> Update(Guid id, SaveAssetRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        return Ok(await scope.Assets.UpdateAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        await scope.Assets.DeleteAsync(id, ct);
        return NoContent();
    }
}
