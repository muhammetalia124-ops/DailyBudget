using DailyBudget.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DailyBudget.Infrastructure.Persistence;

/// <summary>
/// Yalnızca "dotnet ef migrations" komutları için kullanılır. Gerçek bağlantı
/// adresine ihtiyaç duymaz; migration üretimi sırasında geçici bir değer kullanılır.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("DefaultConnection")
            ?? "Host=localhost;Database=dailybudget;Username=postgres;Password=postgres";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .Options;
        return new AppDbContext(options);
    }
}
