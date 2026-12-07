using DailyBudget.Domain.Common;

namespace DailyBudget.Domain.Entities;

/// <summary>
/// Altın / döviz birikimi. <see cref="AssetType"/> belirteci
/// "GOLD" (gram) veya "USD", "EUR", "GBP" gibi döviz kodlarını içerir.
/// </summary>
public class Asset : BaseEntity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    public string AssetType { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal PurchasePrice { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string? Note { get; set; }
}
