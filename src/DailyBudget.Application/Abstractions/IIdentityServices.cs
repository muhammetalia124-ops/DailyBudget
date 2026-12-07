using DailyBudget.Domain.Enums;

namespace DailyBudget.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface ITokenService
{
    string CreateAccessToken(Guid userId, Guid tokenVersion, UserRole role);
    TimeSpan AccessTokenLifetime { get; }
    TimeSpan RefreshTokenLifetime { get; }
    string GenerateRefreshTokenValue();
    string HashRefreshToken(string token);
    string GenerateOpaqueToken(int byteLength = 32);
    string GenerateNumericCode(int digits = 6);
    string HashOpaqueToken(string token);
}

public interface IEmailServiceFactory
{
    IEmailService EmailService { get; }
}
