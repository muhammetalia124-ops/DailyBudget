using DailyBudget.Domain.Common;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Domain.Entities;

public class Transaction : BaseEntity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    /// <summary>Kategori silinirse hareket silinmez, kategori "Kategorisiz" olur (null).</summary>
    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }

    public decimal Amount { get; set; }
    public TransactionType Type { get; set; }
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
}
