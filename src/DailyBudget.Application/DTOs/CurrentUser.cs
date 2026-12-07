using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.DTOs;

public record CurrentUser(Guid Id, string UserName, string Email, UserRole Role, bool IsGuest, Guid TokenVersion)
{
    public static readonly CurrentUser Guest = new(Guid.Empty, "Misafir", "misafir@example.com", UserRole.User, true, Guid.Empty);
}
