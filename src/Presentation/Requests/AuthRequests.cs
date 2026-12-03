namespace DailyBudget.Presentation.Requests;

public sealed record RegisterRequest(string Email, string Password, string? DisplayName);
public sealed record VerifyEmailRequest(string Email, string Code);
public sealed record EmailRequest(string Email);
public sealed record LoginRequest(string Email, string Password);
public sealed record ResetPasswordRequest(string Email, string Code, string Password);
public sealed record DeleteAccountRequest(string Password);
