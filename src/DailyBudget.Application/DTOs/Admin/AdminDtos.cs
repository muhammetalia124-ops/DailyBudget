using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.DTOs.Admin;

public record AdminUserDto(
    Guid Id,
    string UserName,
    string Email,
    UserRole Role,
    bool IsActive,
    bool IsEmailVerified,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset? LockoutEnd);

public record AdminUserQuery(string? Search, int Page = 1, int PageSize = 20);

public record CreateUserRequest(string UserName, string Email, string Password, UserRole Role, bool IsActive);

public record UpdateUserRequest(string UserName, string Email, UserRole Role, bool IsActive);

public record ResetUserPasswordRequest(string NewPassword);
