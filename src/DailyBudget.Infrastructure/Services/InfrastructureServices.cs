using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Application.Services;
using DailyBudget.Domain.Entities;
using DailyBudget.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DailyBudget.Infrastructure.Services;

public class PasswordHasher : IPasswordHasher
{
    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, workFactor: 11);

    public bool Verify(string password, string hash)
    {
        try { return BCrypt.Net.BCrypt.Verify(password, hash); }
        catch { return false; }
    }
}

public class TokenService : ITokenService
{
    private readonly JwtSettings _settings;
    private readonly Microsoft.IdentityModel.Tokens.SymmetricSecurityKey _key;

    public TokenService(IOptions<JwtSettings> settings)
    {
        _settings = settings.Value;
        if (string.IsNullOrWhiteSpace(_settings.Key) || _settings.Key.Length < 32)
            throw new InvalidOperationException(
                "JWT:Key en az 32 karakter olmalıdır. appsettings.json içindeki Jwt bölümünü kontrol edin.");

        _key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.Key));
    }

    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(_settings.AccessTokenMinutes > 0 ? _settings.AccessTokenMinutes : 30);
    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(_settings.RefreshTokenDays > 0 ? _settings.RefreshTokenDays : 30);

    public string CreateAccessToken(Guid userId, Guid tokenVersion, UserRole role)
    {
        var now = DateTime.UtcNow;
        var claims = new List<System.Security.Claims.Claim>
        {
            new(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString()),
            new(System.Security.Claims.ClaimTypes.Role, role.ToString()),
            new("token_version", tokenVersion.ToString()),
            new(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var creds = new Microsoft.IdentityModel.Tokens.SigningCredentials(
            _key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256);

        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: now.Add(AccessTokenLifetime),
            signingCredentials: creds);

        return new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token);
    }

    public string GenerateRefreshTokenValue() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
        .Replace("+", "-").Replace("/", "_").TrimEnd('=');

    public string HashRefreshToken(string token) => Hash(token);

    public string GenerateOpaqueToken(int byteLength = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(byteLength))
        .Replace("+", "-").Replace("/", "_").TrimEnd('=');

    public string GenerateNumericCode(int digits = 6)
    {
        var max = (int)Math.Pow(10, digits);
        var value = RandomNumberGenerator.GetInt32(0, max);
        return value.ToString(new string('0', digits));
    }

    public string HashOpaqueToken(string token) => Hash(token);

    private static string Hash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes);
    }
}

public class Clock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
}

public class EnvironmentInfo : IEnvironmentInfo
{
    private readonly Microsoft.Extensions.Hosting.IHostEnvironment _env;
    public EnvironmentInfo(Microsoft.Extensions.Hosting.IHostEnvironment env) => _env = env;
    public bool IsDevelopment => _env.IsDevelopment();
    public string EnvironmentName => _env.EnvironmentName;
}

public class AppLogger : IAppLogger
{
    private readonly Microsoft.Extensions.Logging.ILogger<AppLogger> _logger;
    public AppLogger(Microsoft.Extensions.Logging.ILogger<AppLogger> logger) => _logger = logger;
    public void Info(string message, params object?[] args) => _logger.Log(
        Microsoft.Extensions.Logging.LogLevel.Information, message, args);
    public void Warn(string message, params object?[] args) => _logger.Log(
        Microsoft.Extensions.Logging.LogLevel.Warning, message, args);
    public void Error(Exception? ex, string message, params object?[] args) => _logger.Log(
        Microsoft.Extensions.Logging.LogLevel.Error, ex, message, args);
}
