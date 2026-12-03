using System.Globalization;
using System.Security.Claims;
using System.Text;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Exceptions;
using DailyBudget.Presentation.Requests;

namespace DailyBudget.Presentation.Endpoints;

public static class BudgetEndpoints
{
    public static IEndpointRouteBuilder MapBudgetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").RequireAuthorization("BudgetOwner");

        api.MapGet("/accounts", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetAccountsAsync(principal.GetSubjectId(), ct));
        api.MapPost("/accounts", async (AccountRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/accounts", await service.CreateAccountAsync(principal.GetSubjectId(),
                new AccountInput(request.Name, request.Kind, request.CurrencyCode, request.OpeningBalance,
                    request.OpeningDate, request.CreditLimit, request.StatementDay, request.PaymentDueDay), ct)));

        api.MapGet("/categories", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetCategoriesAsync(principal.GetSubjectId(), ct));
        api.MapPost("/categories", async (CategoryRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/categories", await service.CreateCategoryAsync(
                principal.GetSubjectId(), new CategoryInput(request.Name, request.Kind), ct)));
        api.MapPut("/categories/{id:guid}", async (
            Guid id, CategoryRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Ok(await service.UpdateCategoryAsync(principal.GetSubjectId(), id, new CategoryInput(request.Name, request.Kind), ct)));
        api.MapDelete("/categories/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
        {
            await service.DeleteCategoryAsync(principal.GetSubjectId(), id, ct);
            return Results.NoContent();
        });

        api.MapGet("/transactions", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetTransactionsAsync(principal.GetSubjectId(), ct));
        api.MapPost("/transactions", async (
            TransactionRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/transactions", await service.CreateTransactionAsync(principal.GetSubjectId(),
                new TransactionInput(request.AccountId, request.CategoryId, request.Type, request.Title,
                    request.Amount, request.CurrencyCode, request.OccurredOn, request.Note, request.AssetType,
                    request.AssetQuantity, request.UnitPriceAtTransaction), ct)));
        api.MapPost("/transfers", async (
            TransferRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/transfers", await service.CreateTransferAsync(principal.GetSubjectId(),
                new TransferInput(request.FromAccountId, request.ToAccountId, request.SentAmount,
                    request.ReceivedAmount, request.OccurredOn, request.Note), ct)));

        api.MapGet("/budgets", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetBudgetsAsync(principal.GetSubjectId(), ct));
        api.MapPost("/budgets", async (BudgetRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/budgets", await service.CreateBudgetAsync(principal.GetSubjectId(),
                new BudgetInput(request.CategoryId, request.Period, request.LimitAmount, request.CurrencyCode,
                    request.CarryUnusedLimit, request.StartsOn), ct)));

        api.MapGet("/goals", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetGoalsAsync(principal.GetSubjectId(), ct));
        api.MapPost("/goals", async (GoalRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/goals", await service.CreateGoalAsync(principal.GetSubjectId(),
                new GoalInput(request.Name, request.TargetAmount, request.CurrencyCode, request.TargetDate), ct)));
        api.MapPost("/goals/{id:guid}/contributions", async (
            Guid id, GoalContributionRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Ok(await service.ContributeToGoalAsync(principal.GetSubjectId(), id, new GoalContributionInput(request.Amount), ct)));

        api.MapGet("/recurring", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetRecurringRulesAsync(principal.GetSubjectId(), ct));
        api.MapPost("/recurring", async (RecurringRequest request, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            Results.Created("/api/recurring", await service.CreateRecurringRuleAsync(principal.GetSubjectId(),
                new RecurringInput(request.AccountId, request.CategoryId, request.Type, request.Title,
                    request.Amount, request.CurrencyCode, request.Frequency, request.RequiresApproval,
                    request.NextRunOn), ct)));
        api.MapGet("/recurring/pending", (ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
            service.GetPendingRecurringAsync(principal.GetSubjectId(), ct));
        api.MapPost("/recurring/pending/{id:guid}/approve", async (
            Guid id, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
        {
            await service.ReviewRecurringOccurrenceAsync(principal.GetSubjectId(), id, true, ct);
            return Results.NoContent();
        });
        api.MapPost("/recurring/pending/{id:guid}/reject", async (
            Guid id, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
        {
            await service.ReviewRecurringOccurrenceAsync(principal.GetSubjectId(), id, false, ct);
            return Results.NoContent();
        });

        api.MapGet("/market-data/catalog", (IMarketDataService service, CancellationToken ct) =>
            service.GetCatalogAsync(ct));
        api.MapGet("/market-data/quote", async (
            string type, string item, string? targetCurrency, IMarketDataService service, CancellationToken ct) =>
            Results.Ok(await service.GetQuoteAsync(type, item, targetCurrency ?? "TRY", ct)));

        api.MapGet("/reports/monthly", async (
            int? year, int? month, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
        {
            var userId = principal.GetSubjectId();
            var reportYear = year ?? DateTime.UtcNow.Year;
            var reportMonth = month ?? DateTime.UtcNow.Month;
            if (reportMonth is < 1 or > 12 || reportYear is < 2000 or > 2200)
            {
                throw new AppException(400, "invalid_report_period", "Rapor dönemi geçersiz.");
            }

            var from = new DateOnly(reportYear, reportMonth, 1);
            var to = from.AddMonths(1);
            var report = await service.GetMonthlyReportAsync(userId, from, to, ct);
            return Results.Ok(new
            {
                Year = reportYear,
                Month = reportMonth,
                report.Totals,
                report.Categories
            });
        });

        api.MapGet("/reports/export", async (
            string? format, ClaimsPrincipal principal, IBudgetService service, CancellationToken ct) =>
        {
            var userId = principal.GetSubjectId();
            var accounts = await service.GetAccountsAsync(userId, ct);
            var categories = await service.GetCategoriesAsync(userId, ct);
            var transactions = await service.GetTransactionsAsync(userId, ct);
            var budgets = await service.GetBudgetsAsync(userId, ct);
            var goals = await service.GetGoalsAsync(userId, ct);
            var recurring = await service.GetRecurringRulesAsync(userId, ct);

            if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
            {
                var csv = new StringBuilder("Id,Date,Type,Title,CategoryId,AccountId,Amount,Currency,Note\r\n");
                foreach (var item in transactions)
                {
                    csv.AppendJoin(',', new[]
                    {
                        item.Id.ToString(),
                        item.OccurredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Csv(item.Type),
                        Csv(item.Title),
                        item.CategoryId?.ToString() ?? "",
                        item.AccountId?.ToString() ?? "",
                        item.Amount.ToString(CultureInfo.InvariantCulture),
                        Csv(item.CurrencyCode),
                        Csv(item.Note ?? "")
                    });
                    csv.Append("\r\n");
                }
                return Results.File(new UTF8Encoding(true).GetBytes(csv.ToString()), "text/csv", "dailybudget-transactions.csv");
            }

            if (format is not null && !string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(400, "unsupported_export_format", "Dosya türü CSV veya JSON olmalı.");
            }

            return Results.Json(new
            {
                ExportedAt = DateTimeOffset.UtcNow,
                Accounts = accounts,
                Categories = categories,
                Transactions = transactions,
                Budgets = budgets,
                Goals = goals,
                Recurring = recurring
            });
        });

        return endpoints;
    }

    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
