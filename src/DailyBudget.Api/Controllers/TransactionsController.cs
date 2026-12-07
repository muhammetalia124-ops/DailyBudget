using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

[ApiController]
[Route("api/transactions")]
public class TransactionsController : BudgetControllerBase
{
    public TransactionsController(CurrentUserAccessor accessor, IUserScopeFactory scopeFactory, IGuestDataProvider guestData)
        : base(accessor, scopeFactory, guestData) { }

    [HttpGet]
    public async Task<ActionResult<PagedResult<TransactionDto>>> List(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? categoryId,
        [FromQuery] TransactionType? type,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        EnsureReadable();
        var filter = new TransactionFilter(from, to, categoryId, type, search, page, pageSize);

        if (IsGuest) return Ok(await GuestData.GetTransactionsAsync(filter, ct));

        await using var scope = ScopeFactory.CreateForCurrentUser();
        return Ok(await scope.Transactions.GetPagedAsync(filter, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TransactionDto>> Get(Guid id, CancellationToken ct)
    {
        EnsureReadable();
        if (IsGuest) throw new Application.Common.GuestForbiddenException();
        await using var scope = ScopeFactory.CreateForCurrentUser();
        return Ok(await scope.Transactions.GetByIdAsync(id, ct));
    }

    [HttpGet("summary")]
    public async Task<ActionResult<MonthlySummaryDto>> Summary([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        EnsureReadable();
        var y = year ?? DateTime.UtcNow.Year;
        var m = month ?? DateTime.UtcNow.Month;

        if (IsGuest) return Ok(await GuestData.GetSummaryAsync(y, m, ct));

        await using var scope = ScopeFactory.CreateForCurrentUser();
        return Ok(await scope.Transactions.GetMonthlySummaryAsync(y, m, ct));
    }

    [HttpPost]
    public async Task<ActionResult<TransactionDto>> Create(SaveTransactionRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        var created = await scope.Transactions.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<TransactionDto>> Update(Guid id, SaveTransactionRequest request, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        return Ok(await scope.Transactions.UpdateAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await using var scope = RequireWritableScope();
        await scope.Transactions.DeleteAsync(id, ct);
        return NoContent();
    }
}
