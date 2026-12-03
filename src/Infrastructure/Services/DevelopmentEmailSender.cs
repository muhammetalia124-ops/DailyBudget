using System.Net;
using System.Text.RegularExpressions;
using DailyBudget.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace DailyBudget.Infrastructure.Services;

public sealed class DevelopmentEmailSender(ILogger<DevelopmentEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string email, string subject, string htmlContent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var body = WebUtility.HtmlDecode(Regex.Replace(htmlContent, "<[^>]*>", Environment.NewLine)).Trim();
        var links = Regex.Matches(htmlContent, "href=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase)
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (links.Length > 0)
        {
            body += $"{Environment.NewLine}{Environment.NewLine}Bağlantı: {string.Join(Environment.NewLine, links)}";
        }

        logger.LogInformation(
            "Yerel e-posta önizlemesi (gönderilmedi). Alıcı: {Recipient}; Konu: {Subject}{NewLine}{Body}",
            email,
            subject,
            Environment.NewLine,
            body);

        return Task.CompletedTask;
    }
}
