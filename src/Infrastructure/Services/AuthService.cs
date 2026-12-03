using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Exceptions;
using DailyBudget.Domain.Entities;
using DailyBudget.Infrastructure.Persistence;
using DailyBudget.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace DailyBudget.Infrastructure.Services;

public sealed class AuthService(
    UserDbContext userDb,
    AdminDbContext adminDb,
    IEmailSender emailSender,
    IConfiguration configuration) : IAuthService
{
    private readonly byte[] _signingKey = GetSigningKey(configuration);

    public async Task RegisterAsync(string email, string password, string? displayName, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        ValidateEmail(normalizedEmail);
        ValidatePassword(password);

        if (await userDb.Users.AnyAsync(x => x.Email == normalizedEmail, cancellationToken) ||
            await adminDb.Admins.AnyAsync(x => x.Email == normalizedEmail, cancellationToken))
        {
            throw new AppException(409, "email_in_use", "Bu e-posta adresi zaten kullanılıyor.");
        }

        var user = new UserAccount
        {
            Email = normalizedEmail,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12)
        };
        userDb.Users.Add(user);

        var templates = await adminDb.CategoryTemplates
            .Where(x => x.IsActive)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);
        foreach (var template in templates)
        {
            userDb.Categories.Add(new BudgetCategory
            {
                UserId = user.Id,
                Name = template.Name,
                Kind = template.Kind
            });
        }

        await userDb.SaveChangesAsync(cancellationToken);
        await SendChallengeAsync(user, "verify-email", "E-posta adresini doğrula", cancellationToken);
    }

    public async Task VerifyEmailAsync(string email, string code, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (user is null || user.EmailVerified)
        {
            throw InvalidChallenge();
        }

        var challenge = await userDb.EmailChallenges
            .Where(x => x.UserId == user.Id && x.Purpose == "verify-email" && x.UsedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (challenge is null || challenge.ExpiresAt <= DateTimeOffset.UtcNow ||
            !TokenMatches(code, challenge.TokenHash))
        {
            throw InvalidChallenge();
        }

        challenge.UsedAt = DateTimeOffset.UtcNow;
        user.EmailVerified = true;
        await userDb.SaveChangesAsync(cancellationToken);
    }

    public async Task ResendVerificationAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (user is not null && !user.EmailVerified && user.IsActive)
        {
            await SendChallengeAsync(user, "verify-email", "E-posta adresini doğrula", cancellationToken);
        }
    }

    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        var now = DateTimeOffset.UtcNow;
        var admin = await adminDb.Admins.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (admin is not null)
        {
            if (admin.LockedUntil > now)
            {
                throw new AppException(429, "login_locked", "Çok fazla hatalı deneme yapıldı. 15 dakika sonra tekrar dene.");
            }

            if (!BCrypt.Net.BCrypt.Verify(password, admin.PasswordHash) || !admin.IsActive)
            {
                await RecordAdminFailureAsync(admin, now, cancellationToken);
                throw InvalidLogin(admin.FailedLoginCount);
            }

            admin.FailedLoginCount = 0;
            admin.LockedUntil = null;
            await adminDb.SaveChangesAsync(cancellationToken);
            return await CreateAdminSessionAsync(admin, cancellationToken);
        }

        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (user is null)
        {
            throw new AppException(401, "invalid_credentials", "E-posta veya şifre hatalı.");
        }

        if (user.LockedUntil > now)
        {
            throw new AppException(429, "login_locked", "Çok fazla hatalı deneme yapıldı. 15 dakika sonra tekrar dene.");
        }

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash) || !user.IsActive)
        {
            await RecordUserFailureAsync(user, now, cancellationToken);
            throw InvalidLogin(user.FailedLoginCount);
        }

        if (!user.EmailVerified)
        {
            throw new AppException(403, "email_not_verified", "Giriş yapmadan önce e-posta adresini doğrula.");
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        await userDb.SaveChangesAsync(cancellationToken);
        return await CreateUserSessionAsync(user, cancellationToken);
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new AppException(401, "invalid_refresh_token", "Oturum süresi doldu. Tekrar giriş yap.");
        }

        var hash = HashToken(refreshToken);
        var adminSession = await adminDb.RefreshSessions
            .Include(x => x.Admin)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (adminSession is not null)
        {
            if (adminSession.RevokedAt is not null)
            {
                await RevokeAdminSessionsAsync(adminSession.AdminId, cancellationToken);
                throw new AppException(401, "refresh_token_reused", "Oturum güvenlik nedeniyle kapatıldı. Tekrar giriş yap.");
            }

            if (adminSession.ExpiresAt <= DateTimeOffset.UtcNow || !adminSession.Admin.IsActive)
            {
                adminSession.RevokedAt = DateTimeOffset.UtcNow;
                await adminDb.SaveChangesAsync(cancellationToken);
                throw new AppException(401, "invalid_refresh_token", "Oturum süresi doldu. Tekrar giriş yap.");
            }

            adminSession.RevokedAt = DateTimeOffset.UtcNow;
            return await CreateAdminSessionAsync(adminSession.Admin, cancellationToken);
        }

        var session = await userDb.RefreshSessions
            .Include(x => x.User)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (session is null)
        {
            throw new AppException(401, "invalid_refresh_token", "Oturum süresi doldu. Tekrar giriş yap.");
        }

        if (session.RevokedAt is not null)
        {
            await RevokeUserSessionsAsync(session.UserId, cancellationToken);
            throw new AppException(401, "refresh_token_reused", "Oturum güvenlik nedeniyle kapatıldı. Tekrar giriş yap.");
        }

        if (session.ExpiresAt <= DateTimeOffset.UtcNow || !session.User.IsActive)
        {
            session.RevokedAt = DateTimeOffset.UtcNow;
            await userDb.SaveChangesAsync(cancellationToken);
            throw new AppException(401, "invalid_refresh_token", "Oturum süresi doldu. Tekrar giriş yap.");
        }

        session.RevokedAt = DateTimeOffset.UtcNow;
        return await CreateUserSessionAsync(session.User, cancellationToken);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = HashToken(refreshToken);
        var userSession = await userDb.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (userSession is not null && userSession.RevokedAt is null)
        {
            userSession.RevokedAt = DateTimeOffset.UtcNow;
            await userDb.SaveChangesAsync(cancellationToken);
        }

        var adminSession = await adminDb.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (adminSession is not null && adminSession.RevokedAt is null)
        {
            adminSession.RevokedAt = DateTimeOffset.UtcNow;
            await adminDb.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<AuthUser?> FindUserAsync(string accessTokenSubject, string role, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(accessTokenSubject, out var id))
        {
            return null;
        }

        if (role == "Admin")
        {
            var admin = await adminDb.Admins.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.IsActive, cancellationToken);
            return admin is null ? null : new AuthUser(admin.Id.ToString(), admin.Email, null, "Admin");
        }

        var user = await userDb.Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.IsActive, cancellationToken);
        return user is null ? null : new AuthUser(user.Id.ToString(), user.Email, user.DisplayName, "User");
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        var admin = await adminDb.Admins.SingleOrDefaultAsync(x => x.Email == normalizedEmail && x.IsActive, cancellationToken);
        if (admin is not null)
        {
            var code = NewCode();
            adminDb.EmailChallenges.Add(new AdminEmailChallenge
            {
                AdminId = admin.Id,
                TokenHash = TokenHasher.Hash(code, _signingKey),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            await adminDb.SaveChangesAsync(cancellationToken);
            await SendEmailCodeAsync(normalizedEmail, code, "Şifreni yenile", "resetPassword", cancellationToken);
            return;
        }

        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Email == normalizedEmail && x.IsActive, cancellationToken);
        if (user is not null)
        {
            await SendChallengeAsync(user, "reset-password", "Şifreni yenile", cancellationToken);
        }
    }

    public async Task ResetPasswordAsync(string email, string code, string password, CancellationToken cancellationToken)
    {
        ValidatePassword(password);
        var normalizedEmail = NormalizeEmail(email);
        var admin = await adminDb.Admins.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        if (admin is not null)
        {
            var challenge = await adminDb.EmailChallenges
                .Where(x => x.AdminId == admin.Id && x.UsedAt == null)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (challenge is null || challenge.ExpiresAt <= DateTimeOffset.UtcNow ||
                !TokenMatches(code, challenge.TokenHash))
            {
                throw InvalidChallenge();
            }

            challenge.UsedAt = DateTimeOffset.UtcNow;
            admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);
            await adminDb.SaveChangesAsync(cancellationToken);
            await RevokeAdminSessionsAsync(admin.Id, cancellationToken);
            return;
        }

        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken);
        var userChallenge = user is null ? null : await userDb.EmailChallenges
            .Where(x => x.UserId == user.Id && x.Purpose == "reset-password" && x.UsedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null || userChallenge is null || userChallenge.ExpiresAt <= DateTimeOffset.UtcNow ||
            !TokenMatches(code, userChallenge.TokenHash))
        {
            throw InvalidChallenge();
        }

        userChallenge.UsedAt = DateTimeOffset.UtcNow;
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12);
        await userDb.SaveChangesAsync(cancellationToken);
        await RevokeUserSessionsAsync(user.Id, cancellationToken);
    }

    public async Task DeleteOwnAccountAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            throw new AppException(401, "invalid_credentials", "Şifre hatalı.");
        }

        await using var transaction = await userDb.Database.BeginTransactionAsync(cancellationToken);
        await userDb.RecurringOccurrences.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.RecurringRules.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.Budgets.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.Transactions.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.Categories.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.FinancialAccounts.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.Goals.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await userDb.Users.Where(x => x.Id == userId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SendChallengeAsync(UserAccount user, string purpose, string title, CancellationToken cancellationToken)
    {
        var code = NewCode();
        userDb.EmailChallenges.Add(new EmailChallenge
        {
            UserId = user.Id,
            Purpose = purpose,
            TokenHash = HashToken(code),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
        });
        await userDb.SaveChangesAsync(cancellationToken);
        await SendEmailCodeAsync(user.Email, code, title, purpose == "verify-email" ? "verifyEmail" : "resetPassword", cancellationToken);
    }

    private async Task SendEmailCodeAsync(string email, string code, string title, string queryName, CancellationToken cancellationToken)
    {
        var publicUrl = configuration["EmailSettings:PublicAppUrl"];
        if (string.IsNullOrWhiteSpace(publicUrl))
        {
            throw new InvalidOperationException("EmailSettings:PublicAppUrl must be configured.");
        }

        var link = $"{publicUrl.TrimEnd('/')}/?{queryName}={Uri.EscapeDataString(email)}&code={Uri.EscapeDataString(code)}";
        var safeLink = System.Net.WebUtility.HtmlEncode(link);
        var html = $"""
            <div style="font-family:Arial,sans-serif;max-width:560px;margin:0 auto;color:#20283a">
              <h2>{System.Net.WebUtility.HtmlEncode(title)}</h2>
              <p>Bu işlem sana aitse aşağıdaki bağlantıyı aç veya 6 haneli kodu kullan.</p>
              <p style="font-size:28px;font-weight:bold;letter-spacing:6px">{code}</p>
              <p><a href="{safeLink}">Devam etmek için tıkla</a></p>
              <p>Bu kod 30 dakika geçerlidir. İşlem sana ait değilse bu e-postayı yok say.</p>
            </div>
            """;
        await emailSender.SendAsync(email, $"DailyBudget - {title}", html, cancellationToken);
    }

    private async Task<AuthResult> CreateUserSessionAsync(UserAccount user, CancellationToken cancellationToken)
    {
        var refresh = CreateRefreshToken();
        var expiresAt = DateTimeOffset.UtcNow.AddDays(7);
        userDb.RefreshSessions.Add(new RefreshSession
        {
            UserId = user.Id,
            TokenHash = HashToken(refresh),
            ExpiresAt = expiresAt
        });
        await userDb.SaveChangesAsync(cancellationToken);
        return new AuthResult(CreateAccessToken(user.Id, user.Email, user.DisplayName, "User"), refresh, "User", user.Email, user.DisplayName);
    }

    private async Task<AuthResult> CreateAdminSessionAsync(AdminAccount admin, CancellationToken cancellationToken)
    {
        var refresh = CreateRefreshToken();
        var expiresAt = DateTimeOffset.UtcNow.AddDays(7);
        adminDb.RefreshSessions.Add(new AdminRefreshSession
        {
            AdminId = admin.Id,
            TokenHash = HashToken(refresh),
            ExpiresAt = expiresAt
        });
        await adminDb.SaveChangesAsync(cancellationToken);
        return new AuthResult(CreateAccessToken(admin.Id, admin.Email, null, "Admin"), refresh, "Admin", admin.Email, null);
    }

    private string CreateAccessToken(Guid id, string email, string? displayName, string role)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, id.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Role, role)
        };
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            claims.Add(new Claim("display_name", displayName));
        }

        var token = new JwtSecurityToken(
            issuer: configuration["Auth:Issuer"] ?? "DailyBudget",
            audience: configuration["Auth:Audience"] ?? "DailyBudgetUsers",
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(15),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(_signingKey), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task RecordUserFailureAsync(UserAccount user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        user.FailedLoginCount = user.LockedUntil <= now ? 1 : user.FailedLoginCount + 1;
        if (user.FailedLoginCount >= 3)
        {
            user.LockedUntil = now.AddMinutes(15);
        }
        await userDb.SaveChangesAsync(cancellationToken);
    }

    private async Task RecordAdminFailureAsync(AdminAccount admin, DateTimeOffset now, CancellationToken cancellationToken)
    {
        admin.FailedLoginCount = admin.LockedUntil <= now ? 1 : admin.FailedLoginCount + 1;
        if (admin.FailedLoginCount >= 3)
        {
            admin.LockedUntil = now.AddMinutes(15);
        }
        await adminDb.SaveChangesAsync(cancellationToken);
    }

    private async Task RevokeUserSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await userDb.RefreshSessions.Where(x => x.UserId == userId && x.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), cancellationToken);
    }

    private async Task RevokeAdminSessionsAsync(Guid adminId, CancellationToken cancellationToken)
    {
        await adminDb.RefreshSessions.Where(x => x.AdminId == adminId && x.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), cancellationToken);
    }

    private string HashToken(string token) => TokenHasher.Hash(token, _signingKey);
    private bool TokenMatches(string token, string expectedHash) => TokenHasher.Matches(token, expectedHash, _signingKey);

    private static byte[] GetSigningKey(IConfiguration configuration)
    {
        var key = configuration["Auth:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            throw new InvalidOperationException("Auth:SigningKey must be configured with at least 32 bytes.");
        }
        return Encoding.UTF8.GetBytes(key);
    }

    private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string CreateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static void ValidateEmail(string email)
    {
        if (email.Length > 320 || !MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "invalid_email", "Geçerli bir e-posta adresi gir.");
        }
    }

    private static void ValidatePassword(string password)
    {
        if (password.Length < 10 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
        {
            throw new AppException(400, "weak_password", "Şifre en az 10 karakter olmalı ve harf ile rakam içermeli.");
        }
    }

    private static AppException InvalidChallenge() =>
        new(400, "invalid_or_expired_code", "Kod hatalı veya süresi dolmuş.");

    private static AppException InvalidLogin(int failedCount) =>
        failedCount >= 3
            ? new AppException(429, "login_locked", "Çok fazla hatalı deneme yapıldı. 15 dakika sonra tekrar dene.")
            : new AppException(401, "invalid_credentials", "E-posta veya şifre hatalı.");
}
