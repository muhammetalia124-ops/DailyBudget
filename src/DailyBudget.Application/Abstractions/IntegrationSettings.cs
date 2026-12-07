namespace DailyBudget.Application.Abstractions;

public interface IEmailService
{
    Task<bool> SendVerificationEmailAsync(string toEmail, string toName, string code, string link, CancellationToken ct = default);
    Task<bool> SendPasswordResetEmailAsync(string toEmail, string toName, string code, string link, CancellationToken ct = default);
}

public record EmailSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "DailyBudget";
    public string PublicAppUrl { get; set; } = "http://localhost:5000";
    public int CodeMinutes { get; set; } = 30;
}

public record ExchangeApiSettings
{
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
    public int CacheMinutes { get; set; } = 30;
}

public record JwtSettings
{
    public string? Key { get; set; }
    public string? Issuer { get; set; }
    public string? Audience { get; set; }
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 30;
}

public record AdminSeedSettings
{
    public string? Email { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
}
