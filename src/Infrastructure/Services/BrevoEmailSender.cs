using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;

namespace DailyBudget.Infrastructure.Services;

public sealed class BrevoEmailSender(HttpClient httpClient, IConfiguration configuration)
    : DailyBudget.Application.Abstractions.IEmailSender
{
    public async Task SendAsync(string email, string subject, string htmlContent, CancellationToken cancellationToken)
    {
        var apiKey = configuration["EmailSettings:ApiKey"];
        var fromEmail = configuration["EmailSettings:FromEmail"];
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail))
        {
            throw new InvalidOperationException("EmailSettings:ApiKey and EmailSettings:FromEmail must be configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
        request.Headers.TryAddWithoutValidation("api-key", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = JsonContent.Create(new
        {
            sender = new
            {
                name = configuration["EmailSettings:FromName"] ?? "DailyBudget",
                email = fromEmail
            },
            to = new[] { new { email } },
            subject,
            htmlContent
        });

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Brevo email request failed with status {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }
    }
}
