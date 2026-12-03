using DailyBudget.Application.DTOs;

namespace DailyBudget.Application.Abstractions;

public interface IAdminService
{
    Task<AdminSummaryDto> GetSummaryAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(string? search, CancellationToken cancellationToken);
    Task SetUserActiveAsync(Guid userId, bool isActive, Guid adminId, CancellationToken cancellationToken);
    Task RequestUserPasswordResetAsync(Guid userId, Guid adminId, CancellationToken cancellationToken);
    Task DeleteUserAsync(Guid userId, string confirmationEmail, Guid adminId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdminUserDto>> GetAdminsAsync(CancellationToken cancellationToken);
    Task AddAdminAsync(string email, Guid adminId, CancellationToken cancellationToken);
    Task SetAdminActiveAsync(Guid targetAdminId, bool isActive, Guid adminId, CancellationToken cancellationToken);
    Task RemoveAdminAsync(Guid targetAdminId, Guid adminId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdminActionDto>> GetAuditAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<CategoryTemplateDto>> GetCategoryTemplatesAsync(CancellationToken cancellationToken);
    Task<CategoryTemplateDto> SaveCategoryTemplateAsync(Guid? id, string name, string kind, bool isActive, int sortOrder, Guid adminId, CancellationToken cancellationToken);
    Task<string> GetMarketDataStatusAsync(CancellationToken cancellationToken);
}
