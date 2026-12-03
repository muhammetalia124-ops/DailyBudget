using DailyBudget.Application.Abstractions;
using DailyBudget.Infrastructure.Persistence;
using DailyBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;

namespace DailyBudget.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var userConnection = configuration.GetConnectionString("UserDbConnection");
        var adminConnection = configuration.GetConnectionString("AdminDbConnection");
        if (string.IsNullOrWhiteSpace(userConnection) || string.IsNullOrWhiteSpace(adminConnection))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:UserDbConnection and ConnectionStrings:AdminDbConnection must be configured.");
        }

        services.AddDbContext<UserDbContext>(options => options.UseNpgsql(userConnection));
        services.AddDbContext<AdminDbContext>(options => options.UseNpgsql(adminConnection));
        if (environment.IsDevelopment())
        {
            services.AddScoped<IEmailSender, DevelopmentEmailSender>();
        }
        else
        {
            services.AddHttpClient<IEmailSender, BrevoEmailSender>();
        }
        services.AddHttpClient("MarketData", client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddMemoryCache();
        services.AddSingleton<IMarketDataService, MarketDataService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IBudgetService, BudgetService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<DatabaseInitializer>();
        services.AddHostedService<RecurringRuleProcessor>();
        return services;
    }
}
