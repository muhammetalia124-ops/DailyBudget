using System.Security.Cryptography;
using System.Text;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Application.Exceptions;
using DailyBudget.Domain.Entities;
using DailyBudget.Infrastructure.Persistence;
using DailyBudget.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DailyBudget.Infrastructure.Services;

public sealed class AdminService(
    UserDbContext userDb,
    AdminDbContext adminDb,
    IEmailSender emailSender,
    IMarketDataService marketData,
    IAuthService authService,
    IConfiguration configuration) : IAdminService
{
    private readonly byte[] _signingKey = GetSigningKey(configuration);

    public async Task<AdminSummaryDto> GetSummaryAsync(CancellationToken cancellationToken)
    {
        var users = userDb.Users.AsNoTracking();
        return new AdminSummaryDto(
            await users.CountAsync(cancellationToken),
            await users.CountAsync(x => x.IsActive, cancellationToken),
            await adminDb.Admins.CountAsync(x => x.IsActive, cancellationToken));
    }

    public async Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(string? search, CancellationToken cancellationToken)
    {
        var users = userDb.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var value = search.Trim().ToLowerInvariant();
            users = users.Where(x => x.Email.Contains(value));
        }

        return await users.OrderByDescending(x => x.CreatedAt)
            .Select(x => new AdminUserDto(x.Id, x.Email, x.DisplayName, x.IsActive, x.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task SetUserActiveAsync(Guid userId, bool isActive, Guid adminId, CancellationToken cancellationToken)
    {
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            throw new AppException(404, "user_not_found", "Kullanıcı bulunamadı.");
        }

        user.IsActive = isActive;
        if (!isActive)
        {
            await userDb.RefreshSessions
                .Where(x => x.UserId == userId && x.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), cancellationToken);
        }
        await userDb.SaveChangesAsync(cancellationToken);
        await AddAuditAsync(adminId, isActive ? "user.enabled" : "user.disabled", userId.ToString(), cancellationToken);
    }

    public async Task RequestUserPasswordResetAsync(Guid userId, Guid adminId, CancellationToken cancellationToken)
    {
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Id == userId && x.IsActive, cancellationToken);
        if (user is null)
        {
            throw new AppException(404, "user_not_found", "Kullanıcı bulunamadı.");
        }

        await authService.RequestPasswordResetAsync(user.Email, cancellationToken);
        await AddAuditAsync(adminId, "user.password-reset-started", userId.ToString(), cancellationToken);
    }

    public async Task DeleteUserAsync(
        Guid userId,
        string confirmationEmail,
        Guid adminId,
        CancellationToken cancellationToken)
    {
        var user = await userDb.Users.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            throw new AppException(404, "user_not_found", "Kullanıcı bulunamadı.");
        }
        if (!string.Equals(user.Email, confirmationEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "confirmation_mismatch", "Onay için kullanıcının e-posta adresini aynen yaz.");
        }

        await AddAuditAsync(adminId, "user.deleted", user.Id.ToString(), cancellationToken);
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

    public async Task<IReadOnlyList<AdminUserDto>> GetAdminsAsync(CancellationToken cancellationToken) =>
        await adminDb.Admins.AsNoTracking()
            .OrderBy(x => x.Email)
            .Select(x => new AdminUserDto(x.Id, x.Email, null, x.IsActive, x.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task AddAdminAsync(string email, Guid adminId, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        ValidateEmail(normalizedEmail);
        if (await adminDb.Admins.AnyAsync(x => x.Email == normalizedEmail, cancellationToken) ||
            await userDb.Users.AnyAsync(x => x.Email == normalizedEmail, cancellationToken))
        {
            throw new AppException(409, "email_in_use", "Bu e-posta adresi zaten kullanılıyor.");
        }

        var admin = new AdminAccount
        {
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)), workFactor: 12)
        };
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        adminDb.Admins.Add(admin);
        adminDb.EmailChallenges.Add(new AdminEmailChallenge
        {
            Admin = admin,
            TokenHash = TokenHasher.Hash(code, _signingKey),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
        });
        await adminDb.SaveChangesAsync(cancellationToken);
        await SendInviteAsync(normalizedEmail, code, cancellationToken);
        await AddAuditAsync(adminId, "admin.added", normalizedEmail, cancellationToken);
    }

    public async Task SetAdminActiveAsync(
        Guid targetAdminId,
        bool isActive,
        Guid adminId,
        CancellationToken cancellationToken)
    {
        var target = await adminDb.Admins.SingleOrDefaultAsync(x => x.Id == targetAdminId, cancellationToken);
        if (target is null)
        {
            throw new AppException(404, "admin_not_found", "Yönetici bulunamadı.");
        }
        if (!isActive && target.IsActive &&
            await adminDb.Admins.CountAsync(x => x.IsActive, cancellationToken) <= 1)
        {
            throw new AppException(409, "last_admin", "Son etkin yönetici devre dışı bırakılamaz.");
        }

        target.IsActive = isActive;
        if (!isActive)
        {
            await adminDb.RefreshSessions
                .Where(x => x.AdminId == targetAdminId && x.RevokedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), cancellationToken);
        }
        await adminDb.SaveChangesAsync(cancellationToken);
        await AddAuditAsync(adminId, isActive ? "admin.enabled" : "admin.disabled", target.Email, cancellationToken);
    }

    public async Task RemoveAdminAsync(Guid targetAdminId, Guid adminId, CancellationToken cancellationToken)
    {
        var target = await adminDb.Admins.SingleOrDefaultAsync(x => x.Id == targetAdminId, cancellationToken);
        if (target is null)
        {
            throw new AppException(404, "admin_not_found", "Yönetici bulunamadı.");
        }
        if (target.IsActive && await adminDb.Admins.CountAsync(x => x.IsActive, cancellationToken) <= 1)
        {
            throw new AppException(409, "last_admin", "Son etkin yönetici silinemez.");
        }

        var email = target.Email;
        await AddAuditAsync(adminId, "admin.removed", email, cancellationToken);
        adminDb.Admins.Remove(target);
        await adminDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AdminActionDto>> GetAuditAsync(CancellationToken cancellationToken) =>
        await adminDb.AuditEntries.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt).Take(200)
            .Select(x => new AdminActionDto(x.Id, x.AdminId, x.Action, x.Target, x.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CategoryTemplateDto>> GetCategoryTemplatesAsync(CancellationToken cancellationToken) =>
        await adminDb.CategoryTemplates.AsNoTracking()
            .OrderBy(x => x.SortOrder)
            .Select(x => new CategoryTemplateDto(x.Id, x.Name, x.Kind, x.IsActive, x.SortOrder))
            .ToListAsync(cancellationToken);

    public async Task<CategoryTemplateDto> SaveCategoryTemplateAsync(
        Guid? id,
        string name,
        string kind,
        bool isActive,
        int sortOrder,
        Guid adminId,
        CancellationToken cancellationToken)
    {
        name = name.Trim();
        kind = kind.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || kind is not ("income" or "expense"))
        {
            throw new AppException(400, "invalid_category_template", "Kategori adı veya türü geçersiz.");
        }

        var template = id is null
            ? new CategoryTemplate()
            : await adminDb.CategoryTemplates.SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
              ?? throw new AppException(404, "template_not_found", "Kategori önerisi bulunamadı.");
        template.Name = name;
        template.Kind = kind;
        template.IsActive = isActive;
        template.SortOrder = sortOrder;
        if (id is null)
        {
            adminDb.CategoryTemplates.Add(template);
        }
        await adminDb.SaveChangesAsync(cancellationToken);
        await AddAuditAsync(adminId, id is null ? "category-template.added" : "category-template.updated",
            template.Id.ToString(), cancellationToken);
        return new CategoryTemplateDto(template.Id, template.Name, template.Kind, template.IsActive, template.SortOrder);
    }

    public async Task<string> GetMarketDataStatusAsync(CancellationToken cancellationToken)
    {
        await marketData.GetCatalogAsync(cancellationToken);
        return "Bağlı";
    }

    private async Task AddAuditAsync(Guid adminId, string action, string target, CancellationToken cancellationToken)
    {
        adminDb.AuditEntries.Add(new AdminAuditEntry { AdminId = adminId, Action = action, Target = target });
        await adminDb.SaveChangesAsync(cancellationToken);
    }

    private async Task SendInviteAsync(string email, string code, CancellationToken cancellationToken)
    {
        var publicUrl = configuration["EmailSettings:PublicAppUrl"];
        if (string.IsNullOrWhiteSpace(publicUrl))
        {
            throw new InvalidOperationException("EmailSettings:PublicAppUrl must be configured.");
        }
        var link = $"{publicUrl.TrimEnd('/')}/?resetPassword={Uri.EscapeDataString(email)}&code={Uri.EscapeDataString(code)}";
        var safeLink = System.Net.WebUtility.HtmlEncode(link);
        var html = $"""
            <div style="font-family:Arial,sans-serif;max-width:560px;margin:0 auto;color:#20283a">
              <h2>Yönetici hesabını etkinleştir</h2>
              <p>Bu e-posta adresine yönetici erişimi verildi. Şifreni belirlemek için bağlantıyı aç.</p>
              <p><a href="{safeLink}">Şifre belirle</a></p>
              <p>Bağlantı 30 dakika geçerlidir.</p>
            </div>
            """;
        await emailSender.SendAsync(email, "DailyBudget - Yönetici hesabı", html, cancellationToken);
    }

    private static byte[] GetSigningKey(IConfiguration configuration)
    {
        var key = configuration["Auth:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            throw new InvalidOperationException("Auth:SigningKey must be configured with at least 32 bytes.");
        }
        return Encoding.UTF8.GetBytes(key);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static void ValidateEmail(string email)
    {
        if (email.Length > 320 || !System.Net.Mail.MailAddress.TryCreate(email, out var address) ||
            !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(400, "invalid_email", "Geçerli bir e-posta adresi gir.");
        }
    }
}
