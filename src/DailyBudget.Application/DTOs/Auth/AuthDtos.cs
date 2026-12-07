using DailyBudget.Domain.Enums;
using System.Text.Json.Serialization;

namespace DailyBudget.Application.DTOs.Auth;

public record RegisterRequest(string UserName, string Email, string Password);
public record RegisterResult(
    string Message,
    bool EmailSent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DevVerificationCode = null);
public record LoginRequest(string Email, string Password);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);
public record ResendVerificationRequest(string Email);
public record VerifyCodeRequest(string Email, string Code);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Code, string NewPassword);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record ChangeUserNameRequest(string NewUserName);
public record DeleteAccountRequest(string Password);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    UserDto User);

public record UserDto(
    Guid Id,
    string UserName,
    string Email,
    UserRole Role,
    bool IsEmailVerified,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

public record MessageResponse(string Message);
