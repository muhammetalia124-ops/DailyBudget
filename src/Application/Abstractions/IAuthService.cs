namespace DailyBudget.Application.Abstractions;

public sealed record AuthResult(string AccessToken, string RefreshToken, string Role, string Email, string? DisplayName);
public sealed record AuthUser(string Id, string Email, string? DisplayName, string Role);

public interface IAuthService
{
    Task RegisterAsync(string email, string password, string? displayName, CancellationToken cancellationToken);
    Task VerifyEmailAsync(string email, string code, CancellationToken cancellationToken);
    Task ResendVerificationAsync(string email, CancellationToken cancellationToken);
    Task<AuthResult> LoginAsync(string email, string password, CancellationToken cancellationToken);
    Task<AuthResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
    Task RevokeAsync(string refreshToken, CancellationToken cancellationToken);
    Task<AuthUser?> FindUserAsync(string accessTokenSubject, string role, CancellationToken cancellationToken);
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken);
    Task ResetPasswordAsync(string email, string code, string password, CancellationToken cancellationToken);
    Task DeleteOwnAccountAsync(Guid userId, string password, CancellationToken cancellationToken);
}
