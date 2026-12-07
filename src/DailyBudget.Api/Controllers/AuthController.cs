using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.DTOs.Auth;
using DailyBudget.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth) => _auth = auth;

    private string? UserAgent => Request.Headers.UserAgent.ToString();

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<RegisterResult>> Register(RegisterRequest request, CancellationToken ct)
        => Ok(await _auth.RegisterAsync(request, UserAgent, ct));

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
        => Ok(await _auth.LoginAsync(request, UserAgent, ct));

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct)
        => Ok(await _auth.RefreshAsync(request.RefreshToken, UserAgent, ct));

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<ActionResult<MessageResponse>> Logout(LogoutRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request.RefreshToken, ct);
        return Ok(new MessageResponse("Çıkış yapıldı."));
    }

    [AllowAnonymous]
    [HttpPost("resend-verification")]
    public async Task<ActionResult<RegisterResult>> ResendVerification(ResendVerificationRequest request, CancellationToken ct)
        => Ok(await _auth.ResendVerificationAsync(request.Email, ct));

    [AllowAnonymous]
    [HttpPost("verify-email")]
    public async Task<ActionResult<MessageResponse>> VerifyEmail(VerifyCodeRequest request, CancellationToken ct)
        => Ok(await _auth.VerifyEmailByCodeAsync(request.Email, request.Code, ct));

    [AllowAnonymous]
    [HttpGet("verify-email/link")]
    public async Task<ActionResult<MessageResponse>> VerifyEmailLink([FromQuery] string token, CancellationToken ct)
        => Ok(await _auth.VerifyEmailByLinkAsync(token, ct));

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<ActionResult<MessageResponse>> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
        => Ok(await _auth.ForgotPasswordAsync(request.Email, ct));

    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<ActionResult<MessageResponse>> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
        => Ok(await _auth.ResetPasswordAsync(request.Email, request.Code, request.NewPassword, ct));

    [AllowAnonymous]
    [HttpPost("reset-password/link")]
    public async Task<ActionResult<MessageResponse>> ResetPasswordLink([FromBody] LinkResetRequest request, CancellationToken ct)
        => Ok(await _auth.ResetPasswordByLinkAsync(request.Token, request.NewPassword, ct));

    [AllowAnonymous]
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me([FromServices] CurrentUserAccessor accessor, CancellationToken ct)
    {
        var user = accessor.Current;
        if (user is null) throw Application.Common.AppException.Unauthorized();
        if (user.IsGuest) return Ok(new UserDto(user.Id, user.UserName, user.Email, user.Role, true, true, DateTimeOffset.UtcNow, null));
        return Ok(await _auth.GetMeAsync(user.Id, user.TokenVersion, ct));
    }

    [Authorize(Policy = "UserOnly")]
    [HttpPut("me/username")]
    public async Task<ActionResult<UserDto>> ChangeUserName(ChangeUserNameRequest request, [FromServices] CurrentUserAccessor accessor, CancellationToken ct)
    {
        var user = AccessGuard.RequireUser(accessor);
        return Ok(await _auth.ChangeUserNameAsync(user.Id, request.NewUserName, ct));
    }

    [Authorize(Policy = "UserOnly")]
    [HttpPut("me/password")]
    public async Task<ActionResult<MessageResponse>> ChangePassword(ChangePasswordRequest request, [FromServices] CurrentUserAccessor accessor, CancellationToken ct)
    {
        var user = AccessGuard.RequireUser(accessor);
        return Ok(await _auth.ChangePasswordAsync(user.Id, request.CurrentPassword, request.NewPassword, ct));
    }

    [Authorize(Policy = "UserOnly")]
    [HttpPost("me/delete")]
    public async Task<ActionResult<MessageResponse>> DeleteAccount(DeleteAccountRequest request, [FromServices] CurrentUserAccessor accessor, CancellationToken ct)
    {
        var user = AccessGuard.RequireUser(accessor);
        await _auth.DeleteAccountAsync(user.Id, request.Password, ct);
        return Ok(new MessageResponse("Hesabınız ve tüm verileriniz silindi."));
    }
}

public record LinkResetRequest(string Token, string NewPassword);
