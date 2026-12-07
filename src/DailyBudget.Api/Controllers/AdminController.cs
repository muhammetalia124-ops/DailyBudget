using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.DTOs.Admin;
using DailyBudget.Application.DTOs.Auth;
using DailyBudget.Application.DTOs.Categories;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

/// <summary>
/// Yönetim paneli. Yalnızca hesap bilgileri ve hazır kategori listesi yönetilir.
/// Hiçbir kullanıcının bütçe hareketi, birikimi ya da özel kategorisi burada yer almaz.
/// </summary>
[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin")]
public class AdminController : ControllerBase
{
    private readonly CurrentUserAccessor _accessor;
    private readonly IAdminService _admin;

    public AdminController(CurrentUserAccessor accessor, IAdminService admin)
    {
        _accessor = accessor;
        _admin = admin;
    }

    [HttpGet("users")]
    public async Task<ActionResult<PagedResult<AdminUserDto>>> Users(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var admin = AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.ListUsersAsync(new AdminUserQuery(search, page, pageSize), ct));
    }

    [HttpPost("users")]
    public async Task<ActionResult<AdminUserDto>> CreateUser(CreateUserRequest request, CancellationToken ct)
    {
        var admin = AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.CreateUserAsync(request, admin.Id, ct));
    }

    [HttpPut("users/{id:guid}")]
    public async Task<ActionResult<AdminUserDto>> UpdateUser(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var admin = AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.UpdateUserAsync(id, request, admin.Id, ct));
    }

    [HttpPost("users/{id:guid}/reset-password")]
    public async Task<ActionResult<MessageResponse>> ResetPassword(Guid id, ResetUserPasswordRequest request, CancellationToken ct)
    {
        AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.ResetUserPasswordAsync(id, request, ct));
    }

    [HttpDelete("users/{id:guid}")]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken ct)
    {
        var admin = AccessGuard.RequireAdmin(_accessor);
        await _admin.DeleteUserAsync(id, admin.Id, ct);
        return NoContent();
    }

    [HttpGet("template-categories")]
    public async Task<ActionResult<IReadOnlyList<TemplateCategoryDto>>> TemplateCategories(CancellationToken ct)
    {
        AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.ListTemplateCategoriesAsync(ct));
    }

    [HttpPost("template-categories")]
    public async Task<ActionResult<TemplateCategoryDto>> CreateTemplateCategory(SaveCategoryRequest request, CancellationToken ct)
    {
        AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.CreateTemplateCategoryAsync(request, ct));
    }

    [HttpPut("template-categories/{id:guid}")]
    public async Task<ActionResult<TemplateCategoryDto>> UpdateTemplateCategory(Guid id, SaveCategoryRequest request, CancellationToken ct)
    {
        AccessGuard.RequireAdmin(_accessor);
        return Ok(await _admin.UpdateTemplateCategoryAsync(id, request, ct));
    }

    [HttpDelete("template-categories/{id:guid}")]
    public async Task<IActionResult> DeleteTemplateCategory(Guid id, CancellationToken ct)
    {
        AccessGuard.RequireAdmin(_accessor);
        await _admin.DeleteTemplateCategoryAsync(id, ct);
        return NoContent();
    }
}
