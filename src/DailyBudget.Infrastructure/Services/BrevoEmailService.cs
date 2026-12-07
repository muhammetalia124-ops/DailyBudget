using System.Net.Http.Json;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace DailyBudget.Infrastructure.Services;

/// <summary>
/// E-posta gönderimi: Brevo HTTP API (POST https://api.brevo.com/v3/smtp/email).
/// Development ortamında Brevo'ya hiç istek atılmaz; kod loglanır.
/// ApiKey ya da FromEmail boşsa mail gönderilmez, uyarı loglanır, uygulama çökmez.
/// </summary>
public class BrevoEmailService : IEmailService
{
    private const string BrevoEndpoint = "https://api.brevo.com/v3/smtp/email";

    private readonly IHttpClientFactory _httpFactory;
    private readonly EmailSettings _settings;
    private readonly IAppLogger _logger;
    private readonly IEnvironmentInfo _env;

    public BrevoEmailService(IHttpClientFactory httpFactory, IOptions<EmailSettings> settings, IAppLogger logger, IEnvironmentInfo env)
    {
        _httpFactory = httpFactory;
        _settings = settings.Value;
        _logger = logger;
        _env = env;
    }

    public Task<bool> SendVerificationEmailAsync(string toEmail, string toName, string code, string link, CancellationToken ct = default)
        => SendAsync(toEmail, toName, "DailyBudget - E-posta Doğrulama",
            BuildCodeBody(toName, "E-posta doğrulama kodun", code, link, "E-postanı doğrula"), ct);

    public Task<bool> SendPasswordResetEmailAsync(string toEmail, string toName, string code, string link, CancellationToken ct = default)
        => SendAsync(toEmail, toName, "DailyBudget - Şifre Sıfırlama",
            BuildCodeBody(toName, "Şifre sıfırlama kodun", code, link, "Şifremi sıfırla"), ct);

    private async Task<bool> SendAsync(string toEmail, string toName, string subject, string html, CancellationToken ct)
    {
        if (_env.IsDevelopment)
        {
            _logger.Info("[DEV] Brevo isteği atılmadı. Kime: {Email}, Konu: {Subject}", toEmail, subject);
            return true;
        }

        if (string.IsNullOrWhiteSpace(_settings.ApiKey) || string.IsNullOrWhiteSpace(_settings.FromEmail))
        {
            _logger.Warn("E-posta gönderilemedi: EmailSettings.ApiKey veya FromEmail boş. Kime: {Email}, Konu: {Subject}", toEmail, subject);
            return false;
        }

        try
        {
            var client = _httpFactory.CreateClient("Brevo");
            using var request = new HttpRequestMessage(HttpMethod.Post, BrevoEndpoint);
            request.Headers.TryAddWithoutValidation("api-key", _settings.ApiKey);
            request.Headers.TryAddWithoutValidation("accept", "application/json");
            request.Content = JsonContent.Create(new
            {
                sender = new { email = _settings.FromEmail, name = _settings.FromName },
                to = new[] { new { email = toEmail, name = toName } },
                subject,
                htmlContent = html
            });

            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                _logger.Warn("Brevo e-posta gönderimi başarısız. HTTP {Status}: {Body}", (int)response.StatusCode, body);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Brevo e-posta gönderiminde hata. Kime: {Email}", toEmail);
            return false;
        }
    }

    private string BuildCodeBody(string toName, string title, string code, string link, string buttonText)
    {
        var minutes = _settings.CodeMinutes > 0 ? _settings.CodeMinutes : 30;
        var name = System.Net.WebUtility.HtmlEncode(toName);
        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:520px;margin:0 auto;padding:24px;color:#0f172a">
              <h2 style="margin:0 0 8px">DailyBudget</h2>
              <p>Merhaba {name},</p>
              <p>{title}:</p>
              <div style="font-size:34px;font-weight:700;letter-spacing:10px;background:#f1f5f9;border-radius:12px;padding:16px;text-align:center;margin:18px 0">{code}</div>
              <p>Bu kod <strong>{minutes} dakika</strong> geçerlidir.</p>
              <p style="margin:24px 0">
                <a href="{link}" style="background:#2563eb;color:#fff;text-decoration:none;padding:12px 22px;border-radius:10px;display:inline-block">{buttonText}</a>
              </p>
              <p style="font-size:12px;color:#64748b">Bağlantı çalışmazsa kopyalayın: {link}</p>
              <p style="font-size:12px;color:#64748b">Bu e-postayı siz talep etmediyseniz dikkate almayın.</p>
            </div>
            """;
    }
}
