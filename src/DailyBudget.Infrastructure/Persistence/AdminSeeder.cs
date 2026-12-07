using DailyBudget.Application.Abstractions;
using DailyBudget.Domain.Entities;
using DailyBudget.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DailyBudget.Infrastructure.Persistence;

/// <summary>
/// appsettings.json içindeki AdminSeed bölümünden ilk admin hesabını oluşturur.
/// Admin zaten varsa (aynı e-posta ya da kullanıcı adı) tekrar oluşturulmaz.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var settings = scope.ServiceProvider.GetRequiredService<IOptions<AdminSeedSettings>>().Value;
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeeder");

        var email = settings.Email?.Trim().ToLowerInvariant();
        var userName = settings.UserName?.Trim();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(settings.Password))
        {
            logger.LogWarning("AdminSeed bilgileri eksik. İlk admin oluşturulmadı.");
            return;
        }

        var exists = await db.Users.AnyAsync(u => u.EmailNormalized == email || u.UserNameNormalized == userName.ToLowerInvariant(), ct);
        if (exists)
        {
            logger.LogInformation("Admin hesabı zaten var, seed atlandı.");
            return;
        }

        var admin = new User
        {
            UserName = userName,
            UserNameNormalized = userName.ToLowerInvariant(),
            Email = email,
            EmailNormalized = email,
            PasswordHash = hasher.Hash(settings.Password),
            Role = UserRole.Admin,
            IsActive = true,
            IsEmailVerified = true
        };
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("İlk admin hesabı oluşturuldu: {Email}", email);
    }
}
