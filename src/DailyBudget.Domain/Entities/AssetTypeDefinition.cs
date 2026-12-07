using DailyBudget.Domain.Common;

namespace DailyBudget.Domain.Entities;

/// <summary>Bilinen altın/döviz türleri ve görünen adları (admin yönetebilir, yalnızca yeni kayıtları etkiler).</summary>
public class AssetTypeDefinition : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Currency { get; set; } = "TRY";
    public int SortOrder { get; set; }
}
