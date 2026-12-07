using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs.Auth;
using DailyBudget.Domain.Entities;
using DailyBudget.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DailyBudget.Application.Services;

public interface IAuthService
{
    Task<RegisterResult> RegisterAsync(RegisterRequest request, string? userAgent, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, string? userAgent, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(string refreshToken, string? userAgent, CancellationToken ct = default);
    Task LogoutAsync(string refreshToken, CancellationToken ct = default);
    Task<RegisterResult> ResendVerificationAsync(string email, CancellationToken ct = default);
    Task<MessageResponse> VerifyEmailByCodeAsync(string email, string code, CancellationToken ct = default);
    Task<MessageResponse> VerifyEmailByLinkAsync(string token, CancellationToken ct = default);
    Task<MessageResponse> ForgotPasswordAsync(string email, CancellationToken ct = default);
    Task<MessageResponse> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct = default);
    Task<MessageResponse> ResetPasswordByLinkAsync(string token, string newPassword, CancellationToken ct = default);
    Task<UserDto> GetMeAsync(Guid userId, Guid tokenVersion, CancellationToken ct = default);
    Task<UserDto> ChangeUserNameAsync(Guid userId, string newUserName, CancellationToken ct = default);
    Task<MessageResponse> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct = default);
    Task DeleteAccountAsync(Guid userId, string password, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private const int MaxFailedAttempts = 3;
    private const int LockoutMinutes = 15;
    private const int MaxCodeAttempts = 10;
    private const int ResendCooldownSeconds = 60;

    private readonly IUserRepository _users;
    private readonly IVerificationCodeRepository _codes;
    private readonly IRepository<RefreshToken> _refreshTokens;
    private readonly IRepository<TemplateCategory> _templates;
    private readonly IRepository<Category> _categories;
    private readonly IPasswordHasher _hasher;
    private readonly ITokenService _tokens;
    private readonly IEmailService _email;
    private readonly IClock _clock;
    private readonly IAppUnitOfWork _uow;
    private readonly IAppLogger _logger;
    private readonly IEnvironmentInfo _env;
    private readonly EmailSettings _emailSettings;

    public AuthService(
        IUserRepository users,
        IVerificationCodeRepository codes,
        IRepository<RefreshToken> refreshTokens,
        IRepository<TemplateCategory> templates,
        IRepository<Category> categories,
        IPasswordHasher hasher,
        ITokenService tokens,
        IEmailService email,
        IClock clock,
        IAppUnitOfWork uow,
        IAppLogger logger,
        IEnvironmentInfo env,
        IOptions<EmailSettings> emailSettings)
    {
        _users = users;
        _codes = codes;
        _refreshTokens = refreshTokens;
        _templates = templates;
        _categories = categories;
        _hasher = hasher;
        _tokens = tokens;
        _email = email;
        _clock = clock;
        _uow = uow;
        _logger = logger;
        _env = env;
        _emailSettings = emailSettings.Value;
    }

    private bool Development => _env.IsDevelopment;
    private int CodeMinutes => _emailSettings.CodeMinutes > 0 ? _emailSettings.CodeMinutes : 30;

    /// <summary>
    /// Yalnızca Development ortamında, 6 haneli kodun açık hali cevaba dönebilsin diye
    /// DB'de "dev:" önekiyle saklanır (Production'da her zaman SHA-256 hash saklanır).
    /// </summary>
    private const string DevCodeMarker = "dev:";

    private static string BuildDevHash(string code) => DevCodeMarker + code;

    public async Task<RegisterResult> RegisterAsync(RegisterRequest request, string? userAgent, CancellationToken ct = default)
    {
        var email = Validation.RequireEmail(request.Email);
        var userName = Validation.RequireUserName(request.UserName);
        var password = Validation.RequirePassword(request.Password);

        if (await _users.EmailExistsAsync(email, null, ct))
            throw new AppException("Bu e-posta adresi zaten kayıtlı.", 409, "validation");
        if (await _users.UserNameExistsAsync(userName, null, ct))
            throw new AppException("Bu kullanıcı adı zaten alınmış.", 409, "validation");

        var user = new User
        {
            UserName = userName,
            UserNameNormalized = userName.ToLowerInvariant(),
            Email = email,
            EmailNormalized = email,
            PasswordHash = _hasher.Hash(password),
            Role = UserRole.User,
            IsActive = true,
            IsEmailVerified = false
        };
        await _users.AddAsync(user, ct);

        // Hazır kategori listesinin o anki kopyası kullanıcıya verilir.
        var templates = await _templates.Query().OrderBy(t => t.SortOrder).ToListAsync(ct);
        _categories.AddRange(templates.Select(t => new Category
        {
            UserId = user.Id,
            Name = t.Name,
            Color = t.Color,
            Icon = t.Icon,
            SortOrder = t.SortOrder
        }));

        await _uow.SaveChangesAsync(ct);

        var (sent, devCode) = await SendVerificationAsync(user, ct);

        var message = sent
            ? "Kayıt alındı. E-postana doğrulama kodu gönderdik."
            : Development
                ? "Kayıt alındı. Geliştirme modunda kod loglara yazıldı (bkz. devVerificationCode)."
                : "Kayıt alındı. E-posta gönderilemedi; kod gelmediyse tekrar gönderebilirsin.";

        return new RegisterResult(message, sent, devCode);
    }

    private async Task<(bool Sent, string? DevCode)> SendVerificationAsync(User user, CancellationToken ct)
    {
        var code = _tokens.GenerateNumericCode(6);
        var linkToken = _tokens.GenerateOpaqueToken(32);
        var now = _clock.UtcNow;

        var entity = new VerificationCode
        {
            UserId = user.Id,
            Purpose = VerificationPurpose.EmailVerification,
            CodeHash = Development ? BuildDevHash(code) : SaltedHash(code),
            LinkTokenHash = _tokens.HashOpaqueToken(linkToken),
            ExpiresAt = now.AddMinutes(CodeMinutes),
            LastSentAt = now
        };

        await _codes.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);

        var link = Validation.BuildUrl(_emailSettings.PublicAppUrl, "/verify-email",
            $"token={Uri.EscapeDataString(linkToken)}");

        if (Development)
        {
            _logger.Info("[DEV] Doğrulama kodu: {Email} -> {Code} | Link: {Link}", user.Email, code, link);
            return (true, code);
        }

        var sent = await _email.SendVerificationEmailAsync(user.Email, user.UserName, code, link, ct);
        return (sent, null);
    }

    private async Task<(bool Sent, string? DevCode)> SendResetAsync(User user, CancellationToken ct)
    {
        var code = _tokens.GenerateNumericCode(6);
        var linkToken = _tokens.GenerateOpaqueToken(32);
        var now = _clock.UtcNow;

        var entity = new VerificationCode
        {
            UserId = user.Id,
            Purpose = VerificationPurpose.PasswordReset,
            CodeHash = Development ? BuildDevHash(code) : SaltedHash(code),
            LinkTokenHash = _tokens.HashOpaqueToken(linkToken),
            ExpiresAt = now.AddMinutes(CodeMinutes),
            LastSentAt = now
        };
        await _codes.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);

        var link = Validation.BuildUrl(_emailSettings.PublicAppUrl, "/reset-password",
            $"token={Uri.EscapeDataString(linkToken)}");

        if (Development)
        {
            _logger.Info("[DEV] Şifre sıfırlama kodu: {Email} -> {Code} | Link: {Link}", user.Email, code, link);
            return (true, code);
        }

        var sent = await _email.SendPasswordResetEmailAsync(user.Email, user.UserName, code, link, ct);
        return (sent, null);
    }

    // Kodlar DB'de saltlı SHA-256 olarak saklanır. Development modunda açık kodu
    // cevaba döndürebilmek için "dev:" önekiyle saklanır; doğrulama aynı mantıkla yapılır.
    private string SaltedHash(string code) => _tokens.HashOpaqueToken("code|" + code);

    private bool CodeMatches(string stored, string code)
    {
        if (stored.StartsWith(DevCodeMarker, StringComparison.Ordinal))
            return string.Equals(stored[DevCodeMarker.Length..], code, StringComparison.Ordinal);
        return string.Equals(stored, SaltedHash(code), StringComparison.Ordinal);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? userAgent, CancellationToken ct = default)
    {
        var email = Validation.RequireEmail(request.Email);
        var user = await _users.GetByEmailAsync(email, ct);

        if (user is null || !_hasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
        {
            if (user is not null)
            {
                user.FailedLoginCount++;
                if (user.FailedLoginCount >= MaxFailedAttempts)
                {
                    user.LockoutEnd = _clock.UtcNow.AddMinutes(LockoutMinutes);
                    user.FailedLoginCount = 0;
                }
                _users.Update(user);
                await _uow.SaveChangesAsync(ct);
            }
            throw new AppException("E-posta veya şifre hatalı.", 401, "invalid_credentials");
        }

        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > _clock.UtcNow)
        {
            var remaining = Math.Max(1, (int)Math.Ceiling((user.LockoutEnd.Value - _clock.UtcNow).TotalMinutes));
            throw new AppException($"Çok fazla hatalı deneme. Hesap {remaining} dakika kilitli.", 423, "locked");
        }

        if (!user.IsActive)
            throw new AppException("Hesabınız yönetici tarafından pasife alınmış.", 403, "inactive");

        if (!user.IsEmailVerified)
            throw new AppException("E-postanı doğrula. Doğrulama kodunu tekrar gönderebilirsin.", 403, "email_not_verified");

        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = _clock.UtcNow;
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);

        return await IssueTokensAsync(user, userAgent, ct);
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, string? userAgent, CancellationToken ct)
    {
        var access = _tokens.CreateAccessToken(user.Id, user.TokenVersion, user.Role);
        var refreshValue = _tokens.GenerateRefreshTokenValue();
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokens.HashRefreshToken(refreshValue),
            ExpiresAt = _clock.UtcNow.Add(_tokens.RefreshTokenLifetime),
            UserAgent = Validation.TrimTo(userAgent, 255)
        };
        await _refreshTokens.AddAsync(refresh, ct);
        await _uow.SaveChangesAsync(ct);

        return new AuthResponse(access, refreshValue, _clock.UtcNow.Add(_tokens.AccessTokenLifetime), ToDto(user));
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken, string? userAgent, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            throw new AppException("Yenileme belirteci gerekli.", 401, "invalid_token");

        var hash = _tokens.HashRefreshToken(refreshToken);
        var token = await _refreshTokens.QueryTracked()
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (token is null || !token.IsActive)
            throw new AppException("Oturumun süresi doldu, lütfen tekrar giriş yap.", 401, "invalid_token");

        var user = await _users.FindAsync(token.UserId, ct);
        if (user is null || !user.IsActive)
            throw new AppException("Oturum geçersiz.", 401, "invalid_token");

        // Rotasyon: eski token iptal edilir.
        token.RevokedAt = _clock.UtcNow;
        var newValue = _tokens.GenerateRefreshTokenValue();
        token.ReplacedByHash = _tokens.HashRefreshToken(newValue);
        _refreshTokens.Update(token);

        var newEntity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = token.ReplacedByHash!,
            ExpiresAt = _clock.UtcNow.Add(_tokens.RefreshTokenLifetime),
            UserAgent = Validation.TrimTo(userAgent, 255)
        };
        await _refreshTokens.AddAsync(newEntity, ct);

        var access = _tokens.CreateAccessToken(user.Id, user.TokenVersion, user.Role);
        await _uow.SaveChangesAsync(ct);

        return new AuthResponse(access, newValue, _clock.UtcNow.Add(_tokens.AccessTokenLifetime), ToDto(user));
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        var hash = _tokens.HashRefreshToken(refreshToken);
        var token = await _refreshTokens.QueryTracked()
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return;
        token.RevokedAt ??= _clock.UtcNow;
        _refreshTokens.Update(token);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<RegisterResult> ResendVerificationAsync(string email, CancellationToken ct = default)
    {
        var normalized = Validation.RequireEmail(email);
        var user = await _users.GetByEmailAsync(normalized, ct);
        // Bilgi sızdırmamak için kullanıcı yoksa da aynı cevap döner.
        if (user is null || user.IsEmailVerified)
            return new RegisterResult("Doğrulama kodu gönderildi (hesabınız zaten doğrulanmışsa gönderilmemiştir).",
                false, null);

        var latest = await _codes.GetLatestAsync(user.Id, VerificationPurpose.EmailVerification, ct);
        if (latest?.LastSentAt is not null &&
            (_clock.UtcNow - latest.LastSentAt.Value).TotalSeconds < ResendCooldownSeconds)
        {
            throw new AppException("Çok sık istek yapıldı. Lütfen bir dakika sonra tekrar dene.", 429, "too_many");
        }

        var (sent, devCode) = await SendVerificationAsync(user, ct);
        return new RegisterResult(sent ? "Doğrulama kodu e-postana gönderildi." : "E-posta gönderilemedi, daha sonra tekrar dene.",
            sent, devCode);
    }

    public async Task<MessageResponse> VerifyEmailByCodeAsync(string email, string code, CancellationToken ct = default)
    {
        var normalized = Validation.RequireEmail(email);
        var user = await _users.GetByEmailAsync(normalized, ct) ?? throw new AppException("Kullanıcı bulunamadı.", 404, "not_found");
        if (user.IsEmailVerified) return new MessageResponse("E-posta zaten doğrulanmış.");

        var vc = await _codes.GetLatestAsync(user.Id, VerificationPurpose.EmailVerification, ct);
        if (vc is null || !vc.IsValid)
            throw new AppException("Kodun süresi dolmuş. Yeni kod isteyebilirsin.", 400, "expired");

        if (vc.Attempts >= MaxCodeAttempts)
            throw new AppException("Çok fazla hatalı deneme. Yeni kod iste.", 429, "too_many");

        if (!CodeMatches(vc.CodeHash, code.Trim()))
        {
            vc.Attempts++;
            _codes.Update(vc);
            await _uow.SaveChangesAsync(ct);
            throw new AppException("Doğrulama kodu hatalı.", 400, "invalid_code");
        }

        vc.UsedAt = _clock.UtcNow;
        user.IsEmailVerified = true;
        _codes.Update(vc);
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);
        return new MessageResponse("E-posta doğrulandı. Artık giriş yapabilirsin.");
    }

    public async Task<MessageResponse> VerifyEmailByLinkAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new AppException("Geçersiz bağlantı.", 400, "validation");
        var hash = _tokens.HashOpaqueToken(token);
        var vc = await _codes.GetByLinkTokenHashAsync(hash, ct);
        if (vc is null || vc.Purpose != VerificationPurpose.EmailVerification)
            throw new AppException("Bağlantı geçersiz.", 400, "validation");
        if (!vc.IsValid) throw new AppException("Bağlantının süresi dolmuş. Yeni kod isteyebilirsin.", 400, "expired");

        var user = await _users.QueryTracked().FirstOrDefaultAsync(u => u.Id == vc.UserId, ct)
            ?? throw new AppException("Kullanıcı bulunamadı.", 404, "not_found");

        vc.UsedAt = _clock.UtcNow;
        user.IsEmailVerified = true;
        _codes.Update(vc);
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);
        return new MessageResponse("E-posta doğrulandı. Artık giriş yapabilirsin.");
    }

    public async Task<MessageResponse> ForgotPasswordAsync(string email, CancellationToken ct = default)
    {
        var normalized = Validation.RequireEmail(email);
        var user = await _users.GetByEmailAsync(normalized, ct);
        var generic = new MessageResponse("Eğer bu adres kayıtlıysa, şifre sıfırlama kodu gönderildi.");

        if (user is null || !user.IsActive) return generic;

        var latest = await _codes.GetLatestAsync(user.Id, VerificationPurpose.PasswordReset, ct);
        if (latest?.LastSentAt is not null &&
            (_clock.UtcNow - latest.LastSentAt.Value).TotalSeconds < ResendCooldownSeconds)
        {
            throw new AppException("Çok sık istek yapıldı. Lütfen bir dakika sonra tekrar dene.", 429, "too_many");
        }

        await SendResetAsync(user, ct);
        return generic;
    }

    public async Task<MessageResponse> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct = default)
    {
        var normalized = Validation.RequireEmail(email);
        var password = Validation.RequirePassword(newPassword);
        var user = await _users.QueryTracked().FirstOrDefaultAsync(u => u.EmailNormalized == normalized, ct)
            ?? throw new AppException("Kod hatalı veya süresi dolmuş.", 400, "invalid_code");

        var vc = await _codes.GetLatestAsync(user.Id, VerificationPurpose.PasswordReset, ct);
        if (vc is null || !vc.IsValid) throw new AppException("Kodun süresi dolmuş. Yeni kod isteyebilirsin.", 400, "expired");
        if (vc.Attempts >= MaxCodeAttempts) throw new AppException("Çok fazla hatalı deneme. Yeni kod iste.", 429, "too_many");

        if (!CodeMatches(vc.CodeHash, code.Trim()))
        {
            vc.Attempts++;
            _codes.Update(vc);
            await _uow.SaveChangesAsync(ct);
            throw new AppException("Sıfırlama kodu hatalı.", 400, "invalid_code");
        }

        await ApplyPasswordResetAsync(user, vc, password, ct);
        return new MessageResponse("Şifren güncellendi. Açık oturumların kapatıldı, yeniden giriş yap.");
    }

    public async Task<MessageResponse> ResetPasswordByLinkAsync(string token, string newPassword, CancellationToken ct = default)
    {
        var password = Validation.RequirePassword(newPassword);
        var hash = _tokens.HashOpaqueToken(token);
        var vc = await _codes.GetByLinkTokenHashAsync(hash, ct);
        if (vc is null || vc.Purpose != VerificationPurpose.PasswordReset)
            throw new AppException("Bağlantı geçersiz.", 400, "validation");
        if (!vc.IsValid) throw new AppException("Bağlantının süresi dolmuş. Yeni bağlantı isteyebilirsin.", 400, "expired");

        var user = await _users.QueryTracked().FirstOrDefaultAsync(u => u.Id == vc.UserId, ct)
            ?? throw new AppException("Kullanıcı bulunamadı.", 404, "not_found");

        await ApplyPasswordResetAsync(user, vc, password, ct);
        return new MessageResponse("Şifren güncellendi. Açık oturumların kapatıldı, yeniden giriş yap.");
    }

    private async Task ApplyPasswordResetAsync(User user, VerificationCode vc, string password, CancellationToken ct)
    {
        vc.UsedAt = _clock.UtcNow;
        user.PasswordHash = _hasher.Hash(password);
        user.TokenVersion = Guid.NewGuid(); // tüm JWT'ler geçersiz olur
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;

        var active = await _refreshTokens.QueryTracked().Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = _clock.UtcNow;

        _codes.Update(vc);
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetMeAsync(Guid userId, Guid tokenVersion, CancellationToken ct = default)
    {
        var user = await _users.FindAsync(userId, ct) ?? throw AppException.Unauthorized("Oturum geçersiz.");
        if (user.TokenVersion != tokenVersion) throw AppException.Unauthorized("Oturum sona erdi, tekrar giriş yap.");
        return ToDto(user);
    }

    public async Task<UserDto> ChangeUserNameAsync(Guid userId, string newUserName, CancellationToken ct = default)
    {
        var userName = Validation.RequireUserName(newUserName);
        var user = await _users.FindAsync(userId, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");
        if (await _users.UserNameExistsAsync(userName, userId, ct))
            throw new AppException("Bu kullanıcı adı zaten alınmış.", 409, "validation");

        user.UserName = userName;
        user.UserNameNormalized = userName.ToLowerInvariant();
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task<MessageResponse> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var password = Validation.RequirePassword(newPassword);
        var user = await _users.FindAsync(userId, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");
        if (!_hasher.Verify(currentPassword ?? string.Empty, user.PasswordHash))
            throw new AppException("Mevcut şifren hatalı.", 400, "invalid_password");

        user.PasswordHash = _hasher.Hash(password);
        user.TokenVersion = Guid.NewGuid();
        var active = await _refreshTokens.QueryTracked().Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = _clock.UtcNow;
        _users.Update(user);
        await _uow.SaveChangesAsync(ct);
        return new MessageResponse("Şifren güncellendi. Lütfen yeniden giriş yap.");
    }

    /// <summary>Kullanıcı hesabını ve tüm verisini (kategoriler, hareketler, birikimler, oturumlar) siler.</summary>
    public async Task DeleteAccountAsync(Guid userId, string password, CancellationToken ct = default)
    {
        var user = await _users.FindAsync(userId, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");
        if (!_hasher.Verify(password ?? string.Empty, user.PasswordHash))
            throw new AppException("Şifren hatalı.", 400, "invalid_password");
        if (user.Role == UserRole.Admin)
            throw new AppException("Admin hesabı kendi hesabını buradan silemez. Yönetim panelinden başka bir admin silebilir.", 403, "forbidden");

        _users.Remove(user);
        await _uow.SaveChangesAsync(ct);
    }

    public static UserDto ToDto(User u) => new(u.Id, u.UserName, u.Email, u.Role, u.IsEmailVerified, u.IsActive, u.CreatedAt, u.LastLoginAt);
}
