using DailyBudget.Domain.Common;

namespace DailyBudget.Domain.Entities;

public class Category : BaseEntity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Color { get; set; }
    public string? Icon { get; set; }
    public int SortOrder { get; set; }

    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
}
