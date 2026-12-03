namespace DailyBudget.Application.Abstractions;

public interface IEmailSender
{
    Task SendAsync(string email, string subject, string htmlContent, CancellationToken cancellationToken);
}
