using DailyBudget.Domain.Common;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Domain.Entities;

public class User : BaseEntity
{
    public string UserName { get; set; } = string.Empty;
    public string UserNameNormalized { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EmailNormalized { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.User;
    public bool IsActive { get; set; } = true;
    public bool IsEmailVerified { get; set; }

    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    // Şifre değişince mevcut tüm JWT'leri geçersiz kılmak için bu değer değiştirilir.
    public Guid TokenVersion { get; set; } = Guid.NewGuid();

    public ICollection<Category> Categories { get; set; } = new List<Category>();
    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    public ICollection<Asset> Assets { get; set; } = new List<Asset>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<VerificationCode> VerificationCodes { get; set; } = new List<VerificationCode>();
}
