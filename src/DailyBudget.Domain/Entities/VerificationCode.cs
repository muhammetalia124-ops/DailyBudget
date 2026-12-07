using DailyBudget.Domain.Common;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Domain.Entities;

/// <summary>E-posta doğrulama / şifre sıfırlama için 6 haneli kod ve tek tık bağlantı belirteci.</summary>
public class VerificationCode : BaseEntity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    public VerificationPurpose Purpose { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string LinkTokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? LastSentAt { get; set; }
    public int Attempts { get; set; }

    public bool IsValid => UsedAt is null && ExpiresAt > DateTimeOffset.UtcNow;
}
