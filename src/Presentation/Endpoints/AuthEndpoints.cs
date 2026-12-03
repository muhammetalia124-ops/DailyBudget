using System.Security.Claims;
using DailyBudget.Application.Abstractions;
using DailyBudget.Presentation.Requests;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;

namespace DailyBudget.Presentation.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth");

        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { token = tokens.RequestToken });
        }).AllowAnonymous();

        auth.MapPost("/register", async (
            RegisterRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.RegisterAsync(request.Email, request.Password, request.DisplayName, cancellationToken);
            return Results.Accepted(value: new { message = "E-postana doğrulama kodu gönderdik." });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/verify-email", async (
            VerifyEmailRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.VerifyEmailAsync(request.Email, request.Code, cancellationToken);
            return Results.Ok(new { message = "E-posta adresin doğrulandı. Giriş yapabilirsin." });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/resend-verification", async (
            EmailRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.ResendVerificationAsync(request.Email, cancellationToken);
            return Results.Ok(new { message = "E-posta adresin kayıtlıysa yeni kod gönderdik." });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/login", async (
            LoginRequest request, HttpContext context, IAuthService service, CancellationToken cancellationToken) =>
        {
            var result = await service.LoginAsync(request.Email, request.Password, cancellationToken);
            SetSessionCookies(context, result);
            return Results.Ok(new { email = result.Email, displayName = result.DisplayName, role = result.Role });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/refresh", async (
            HttpContext context, IAuthService service, CancellationToken cancellationToken) =>
        {
            if (!context.Request.Cookies.TryGetValue(CookieNames.Refresh, out var refreshToken))
            {
                return Results.Unauthorized();
            }
            var result = await service.RefreshAsync(refreshToken, cancellationToken);
            SetSessionCookies(context, result);
            return Results.Ok(new { email = result.Email, displayName = result.DisplayName, role = result.Role });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/logout", async (
            HttpContext context, IAuthService service, CancellationToken cancellationToken) =>
        {
            context.Request.Cookies.TryGetValue(CookieNames.Refresh, out var refreshToken);
            await service.RevokeAsync(refreshToken ?? "", cancellationToken);
            ClearSessionCookies(context);
            return Results.NoContent();
        }).AllowAnonymous();

        auth.MapPost("/forgot-password", async (
            EmailRequest request, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.RequestPasswordResetAsync(request.Email, cancellationToken);
            return Results.Ok(new { message = "E-posta adresin kayıtlıysa şifre yenileme bağlantısı gönderdik." });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapPost("/reset-password", async (
            ResetPasswordRequest request, HttpContext context, IAuthService service, CancellationToken cancellationToken) =>
        {
            await service.ResetPasswordAsync(request.Email, request.Code, request.Password, cancellationToken);
            ClearSessionCookies(context);
            return Results.Ok(new { message = "Şifren güncellendi. Yeni şifrenle giriş yapabilirsin." });
        }).AllowAnonymous().RequireRateLimiting("auth");

        auth.MapGet("/me", async (
            ClaimsPrincipal principal, IAuthService service, CancellationToken cancellationToken) =>
        {
            var subject = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var role = principal.FindFirstValue(ClaimTypes.Role) ?? "";
            if (subject is null)
            {
                return Results.Unauthorized();
            }
            var user = await service.FindUserAsync(subject, role, cancellationToken);
            return user is null ? Results.Unauthorized() : Results.Ok(user);
        }).RequireAuthorization();

        auth.MapPost("/delete-account", async (
            DeleteAccountRequest request, ClaimsPrincipal principal, HttpContext context,
            IAuthService service, CancellationToken cancellationToken) =>
        {
            var userId = principal.GetSubjectId();
            await service.DeleteOwnAccountAsync(userId, request.Password, cancellationToken);
            ClearSessionCookies(context);
            return Results.NoContent();
        }).RequireAuthorization("User");

        return endpoints;
    }

    public static void SetSessionCookies(HttpContext context, AuthResult result)
    {
        var isProduction = context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsProduction();
        context.Response.Cookies.Append(CookieNames.Access, result.AccessToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = isProduction || context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/api",
            MaxAge = TimeSpan.FromMinutes(15),
            IsEssential = true
        });
        context.Response.Cookies.Append(CookieNames.Refresh, result.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = isProduction || context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth",
            MaxAge = TimeSpan.FromDays(7),
            IsEssential = true
        });
    }

    public static void ClearSessionCookies(HttpContext context)
    {
        var secure = context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsProduction() || context.Request.IsHttps;
        context.Response.Cookies.Delete(CookieNames.Access, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Path = "/api"
        });
        context.Response.Cookies.Delete(CookieNames.Refresh, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth"
        });
    }
}

public static class CookieNames
{
    public const string Access = "dailybudget_access";
    public const string Refresh = "dailybudget_refresh";
}

public static class PrincipalExtensions
{
    public static Guid GetSubjectId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(value, out var id))
        {
            throw new InvalidOperationException("The authenticated principal has no valid subject.");
        }
        return id;
    }
}
