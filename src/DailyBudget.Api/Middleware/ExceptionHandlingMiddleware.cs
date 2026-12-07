using DailyBudget.Api.Auth;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs;
using DailyBudget.Domain.Enums;

namespace DailyBudget.Api.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AppException ex)
        {
            await WriteAsync(context, ex.StatusCode, ex.Message, ex.Code);
        }
        catch (BadHttpRequestException ex)
        {
            await WriteAsync(context, 400, "Geçersiz istek: " + ex.Message, "bad_request");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // İstemci isteği iptal etti; yanıt yazılmaz.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Beklenmeyen hata: {Path}", context.Request.Path);
            await WriteAsync(context, 500, "Beklenmeyen bir hata oluştu. Lütfen tekrar deneyin.", "server_error");
        }
    }

    private static async Task WriteAsync(HttpContext context, int status, string message, string? code)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new { message, code });
    }
}

/// <summary>Giriş yapmış kullanıcı / misafir bilgisini her istekte çözer ve fırlatılan hataları yakalar.</summary>
public class CurrentUserMiddleware
{
    private readonly RequestDelegate _next;

    public CurrentUserMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, CurrentUserAccessor accessor)
    {
        await accessor.ResolveAsync(context.RequestAborted);
        await _next(context);
    }
}

/// <summary>
/// Bütçe verilerine erişim kuralları: normal kullanıcı kendi verisine, misafir
/// yalnızca örnek verilere erişebilir, admin bu uç noktalara hiç erişemez.
/// Bu kontrol yalnızca arayüzde değil sunucuda da uygulanır.
/// </summary>
public static class AccessGuard
{
    /// <summary>Yalnızca normal kullanıcı için izin verir.</summary>
    public static CurrentUser RequireUser(CurrentUserAccessor accessor)
    {
        var user = accessor.Current;
        if (user is null) throw AppException.Unauthorized();
        if (user.IsGuest) throw new GuestForbiddenException();
        if (user.Role == UserRole.Admin) throw AppException.Forbidden("Yönetici hesabı bütçe verilerine erişemez.");
        return user;
    }

    /// <summary>Kullanıcı ya da misafir için izin verir (misafir örnek veri görür).</summary>
    public static CurrentUser RequireUserOrGuest(CurrentUserAccessor accessor)
    {
        var user = accessor.Current;
        if (user is null) throw AppException.Unauthorized();
        if (user.Role == UserRole.Admin && !user.IsGuest) throw AppException.Forbidden("Yönetici hesabı bütçe verilerine erişemez.");
        return user;
    }

    public static CurrentUser RequireAdmin(CurrentUserAccessor accessor)
    {
        var user = accessor.Current;
        if (user is null) throw AppException.Unauthorized();
        if (user.IsGuest || user.Role != UserRole.Admin)
            throw AppException.Forbidden("Bu alana yalnızca yönetici erişebilir.");
        return user;
    }
}
