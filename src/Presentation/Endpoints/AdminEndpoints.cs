using System.Security.Claims;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Exceptions;
using DailyBudget.Presentation.Requests;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Presentation.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin").RequireAuthorization("Admin");

        admin.MapGet("/summary", (IAdminService service, CancellationToken ct) =>
            service.GetSummaryAsync(ct));
        admin.MapGet("/users", (string? search, IAdminService service, CancellationToken ct) =>
            service.GetUsersAsync(search, ct));
        admin.MapPatch("/users/{id:guid}/active", async (
            Guid id, SetActiveRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.SetUserActiveAsync(id, request.IsActive, principal.GetSubjectId(), ct);
            return Results.NoContent();
        });
        admin.MapPost("/users/{id:guid}/password-reset", async (
            Guid id, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.RequestUserPasswordResetAsync(id, principal.GetSubjectId(), ct);
            return Results.Ok(new { message = "Kullanıcıya şifre yenileme e-postası gönderildi." });
        });
        admin.MapDelete("/users/{id:guid}", async (
            Guid id, [FromBody] DeleteUserRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.DeleteUserAsync(id, request.ConfirmationEmail, principal.GetSubjectId(), ct);
            return Results.NoContent();
        });

        admin.MapGet("/admins", (IAdminService service, CancellationToken ct) =>
            service.GetAdminsAsync(ct));
        admin.MapPost("/admins", async (
            AddAdminRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.AddAdminAsync(request.Email, principal.GetSubjectId(), ct);
            return Results.Accepted(value: new { message = "Yönetici daveti e-postayla gönderildi." });
        });
        admin.MapPatch("/admins/{id:guid}/active", async (
            Guid id, SetActiveRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.SetAdminActiveAsync(id, request.IsActive, principal.GetSubjectId(), ct);
            return Results.NoContent();
        });
        admin.MapDelete("/admins/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
        {
            await service.RemoveAdminAsync(id, principal.GetSubjectId(), ct);
            return Results.NoContent();
        });

        admin.MapGet("/category-templates", (IAdminService service, CancellationToken ct) =>
            service.GetCategoryTemplatesAsync(ct));
        admin.MapPost("/category-templates", async (
            CategoryTemplateRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
            Results.Created("/api/admin/category-templates",
                await service.SaveCategoryTemplateAsync(null, request.Name, request.Kind, request.IsActive,
                    request.SortOrder, principal.GetSubjectId(), ct)));
        admin.MapPut("/category-templates/{id:guid}", async (
            Guid id, CategoryTemplateRequest request, ClaimsPrincipal principal, IAdminService service, CancellationToken ct) =>
            Results.Ok(await service.SaveCategoryTemplateAsync(id, request.Name, request.Kind, request.IsActive,
                request.SortOrder, principal.GetSubjectId(), ct)));
        admin.MapGet("/audit", (IAdminService service, CancellationToken ct) =>
            service.GetAuditAsync(ct));
        admin.MapGet("/market-data/status", async (IAdminService service, CancellationToken ct) =>
            Results.Ok(new { status = await service.GetMarketDataStatusAsync(ct) }));
        admin.MapGet("/reports", (IAdminService service, CancellationToken ct) =>
            service.GetSummaryAsync(ct));

        return endpoints;
    }
}
