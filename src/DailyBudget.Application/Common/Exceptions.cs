namespace DailyBudget.Application.Common;

/// <summary>İş kurallarından kaynaklanan hatalar. API katmanı HTTP kodu olarak döndürür.</summary>
public class AppException : Exception
{
    public int StatusCode { get; }
    public string? Code { get; }

    public AppException(string message, int statusCode = 400, string? code = null) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public static AppException NotFound(string message = "Kayıt bulunamadı.") => new(message, 404, "not_found");
    public static AppException Forbidden(string message = "Bu işlem için yetkiniz yok.") => new(message, 403, "forbidden");
    public static AppException Unauthorized(string message = "Giriş yapmalısınız.") => new(message, 401, "unauthorized");
}

/// <summary>Misafir kullanıcı için sunucu tarafı engel.</summary>
public class GuestForbiddenException : AppException
{
    public const string GuestMessage = "Bunun için kayıt olmalısın.";
    public const string GuestCode = "guest_forbidden";

    public GuestForbiddenException() : base(GuestMessage, 403, GuestCode) { }
}

/// <summary>Giriş gerektiren, ama misafir görüntülemesine izin verilen sorgular için sarmalayıcı.</summary>
public record GuestableResult<T>(T Value, bool IsSample);
