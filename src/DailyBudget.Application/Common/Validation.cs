using System.Text.RegularExpressions;

namespace DailyBudget.Application.Common;

public static partial class Validation
{
    public static readonly Regex EmailRegex =
        new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static readonly Regex UserNameRegex =
        new(@"^[a-zA-Z0-9_.\-]{3,32}$", RegexOptions.Compiled);

    public static string RequireEmail(string? email)
    {
        var value = (email ?? string.Empty).Trim();
        if (value.Length == 0) throw new AppException("E-posta zorunludur.", 400, "validation");
        if (value.Length > 254 || !EmailRegex.IsMatch(value))
            throw new AppException("Geçerli bir e-posta adresi girin.", 400, "validation");
        return value.ToLowerInvariant();
    }

    public static string RequireUserName(string? userName)
    {
        var value = (userName ?? string.Empty).Trim();
        if (value.Length < 3 || value.Length > 32)
            throw new AppException("Kullanıcı adı 3-32 karakter arasında olmalıdır.", 400, "validation");
        if (!UserNameRegex.IsMatch(value))
            throw new AppException("Kullanıcı adı yalnızca harf, rakam, nokta, tire ve alt çizgi içerebilir.", 400, "validation");
        return value;
    }

    public static string RequirePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            throw new AppException("Şifre en az 6 karakter olmalıdır.", 400, "validation");
        if (password.Length > 128)
            throw new AppException("Şifre en fazla 128 karakter olabilir.", 400, "validation");
        return password;
    }

    public static string RequireCode(string? code)
    {
        var value = (code ?? string.Empty).Trim();
        if (!Regex.IsMatch(value, @"^\d{6}$"))
            throw new AppException("Doğrulama kodu 6 haneli olmalıdır.", 400, "validation");
        return value;
    }

    public static string RequireCategoryName(string? name)
    {
        var value = (name ?? string.Empty).Trim();
        if (value.Length == 0) throw new AppException("Kategori adı zorunludur.", 400, "validation");
        if (value.Length > 64) throw new AppException("Kategori adı en fazla 64 karakter olabilir.", 400, "validation");
        return value;
    }

    public static string? NormalizeColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color)) return null;
        var c = color.Trim();
        if (!Regex.IsMatch(c, @"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")) return null;
        return c;
    }

    public static string? TrimTo(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length <= max ? v : v[..max];
    }

    public static string BuildUrl(string? publicAppUrl, string path, string query)
    {
        var baseUrl = string.IsNullOrWhiteSpace(publicAppUrl) ? "http://localhost:5000" : publicAppUrl.Trim();
        if (!baseUrl.Contains("://", StringComparison.Ordinal)) baseUrl = "http://" + baseUrl;
        baseUrl = baseUrl.TrimEnd('/');
        var normalizedPath = path.StartsWith('/') ? path : "/" + path;
        return $"{baseUrl}{normalizedPath}?{query}";
    }
}
