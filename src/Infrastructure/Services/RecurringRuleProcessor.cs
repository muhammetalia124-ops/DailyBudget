using DailyBudget.Domain.Entities;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DailyBudget.Infrastructure.Services;

public sealed class RecurringRuleProcessor(
    IServiceScopeFactory scopeFactory,
    ILogger<RecurringRuleProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessDueRulesAsync(stoppingToken);
            }
            catch (DbUpdateException exception)
            {
                logger.LogError(exception, "A recurring budget entry could not be saved.");
            }
            catch (NpgsqlException exception)
            {
                logger.LogError(exception, "The database was unavailable while processing recurring entries.");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }

    private async Task ProcessDueRulesAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UserDbContext>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var rules = await db.RecurringRules
            .Where(x => x.IsActive && x.NextRunOn <= today)
            .OrderBy(x => x.NextRunOn)
            .ToListAsync(cancellationToken);

        foreach (var rule in rules)
        {
            var processed = 0;
            while (rule.NextRunOn <= today && processed < 24)
            {
                var scheduledOn = rule.NextRunOn;
                var alreadyCreated = await db.RecurringOccurrences.AnyAsync(
                    x => x.UserId == rule.UserId && x.RuleId == rule.Id && x.ScheduledOn == scheduledOn,
                    cancellationToken);
                if (!alreadyCreated)
                {
                    var occurrence = new RecurringOccurrence
                    {
                        UserId = rule.UserId,
                        RuleId = rule.Id,
                        AccountId = rule.AccountId,
                        CategoryId = rule.CategoryId,
                        Type = rule.Type,
                        Title = rule.Title,
                        Amount = rule.Amount,
                        CurrencyCode = rule.CurrencyCode,
                        ScheduledOn = scheduledOn,
                        Status = rule.RequiresApproval ? "pending" : "posted"
                    };
                    db.RecurringOccurrences.Add(occurrence);
                    if (!rule.RequiresApproval)
                    {
                        db.Transactions.Add(new FinancialTransaction
                        {
                            UserId = rule.UserId,
                            AccountId = rule.AccountId,
                            CategoryId = rule.CategoryId,
                            Type = rule.Type,
                            Title = rule.Title,
                            Amount = rule.Amount,
                            CurrencyCode = rule.CurrencyCode,
                            OccurredOn = scheduledOn
                        });
                    }
                }

                rule.NextRunOn = rule.Frequency == "weekly"
                    ? scheduledOn.AddDays(7)
                    : scheduledOn.AddMonths(1);
                await db.SaveChangesAsync(cancellationToken);
                processed++;
            }
        }
    }
}
