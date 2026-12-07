using DailyBudget.Domain.Common;

namespace DailyBudget.Domain.Entities;

/// <summary>
/// Admin'in yönettiği hazır kategori listesi. Yeni kullanıcı kayıt olunca bu
/// listenin o anki kopyası kullanıcının kategorileri olarak oluşturulur.
/// Yalnızca yeni kayıtları etkiler.
/// </summary>
public class TemplateCategory : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Color { get; set; }
    public string? Icon { get; set; }
    public int SortOrder { get; set; }
}
