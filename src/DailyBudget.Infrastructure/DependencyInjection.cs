using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Services;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DailyBudget.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<EmailSettings>(configuration.GetSection("EmailSettings"));
        services.Configure<ExchangeApiSettings>(configuration.GetSection("ExchangeApi"));

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration["DefaultConnection"]
            ?? throw new InvalidOperationException("Bağlantı adresi bulunamadı. DefaultConnection ayarını kontrol edin.");

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                // Neon gibi sunucusuz PostgreSQL'lerde bağlantı kopunca otomatik tekrar deneme.
                npgsql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorCodesToAdd: null);
                npgsql.CommandTimeout(60);
            });
        });

        services.AddScoped<IAppUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(Persistence.Repository<>));
        services.AddScoped<IUserRepository, Persistence.UserRepository>();
        services.AddScoped<IVerificationCodeRepository, Persistence.VerificationCodeRepository>();
        services.AddScoped<IAssetTypeDefinitionRepository, Persistence.AssetTypeDefinitionRepository>();

        // Uygulama servisleri
        services.AddScoped<TransactionService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<AssetService>();
        services.AddScoped<AuthService>();
        services.AddScoped<IAuthService>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IGuestDataProvider, GuestDataProvider>();
        services.AddScoped<IUserScopeFactory, Services.UserScopeFactory>();

        // Kimlik, token, kriptografi
        services.AddSingleton<IPasswordHasher, Services.PasswordHasher>();
        services.AddSingleton<ITokenService, Services.TokenService>();
        services.AddSingleton<IClock, Services.Clock>();
        services.AddSingleton<IEnvironmentInfo, Services.EnvironmentInfo>();
        services.AddSingleton<IAppLogger, Services.AppLogger>();
        services.AddSingleton<IExchangeRateService, Services.ExchangeRateService>();
        services.AddScoped<IEmailService, Services.BrevoEmailService>();

        services.AddHttpClient("Brevo");
        services.AddHttpClient("ExchangeApi");
        services.AddHttpClient("General");

        return services;
    }
}
