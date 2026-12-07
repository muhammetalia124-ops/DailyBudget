using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.DTOs;
using DailyBudget.Application.DTOs.Admin;
using DailyBudget.Application.DTOs.Auth;
using DailyBudget.Application.DTOs.Categories;
using DailyBudget.Application.DTOs.Transactions;
using DailyBudget.Domain.Entities;
using DailyBudget.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Application.Services;

public interface IAdminService
{
    Task<PagedResult<AdminUserDto>> ListUsersAsync(AdminUserQuery query, CancellationToken ct = default);
    Task<AdminUserDto> CreateUserAsync(CreateUserRequest request, Guid actorId, CancellationToken ct = default);
    Task<AdminUserDto> UpdateUserAsync(Guid id, UpdateUserRequest request, Guid actorId, CancellationToken ct = default);
    Task<MessageResponse> ResetUserPasswordAsync(Guid id, ResetUserPasswordRequest request, CancellationToken ct = default);
    Task DeleteUserAsync(Guid id, Guid actorId, CancellationToken ct = default);

    Task<IReadOnlyList<TemplateCategoryDto>> ListTemplateCategoriesAsync(CancellationToken ct = default);
    Task<TemplateCategoryDto> CreateTemplateCategoryAsync(SaveCategoryRequest request, CancellationToken ct = default);
    Task<TemplateCategoryDto> UpdateTemplateCategoryAsync(Guid id, SaveCategoryRequest request, CancellationToken ct = default);
    Task DeleteTemplateCategoryAsync(Guid id, CancellationToken ct = default);
}

/// <summary>
/// Yönetici servisi. ÖNEMLİ: Bu servis hiçbir kullanıcının bütçe hareketine,
/// birikimine, kategorisine erişmez. Yalnızca hesap bilgileri ve hazır kategori
/// listesi yönetilir.
/// </summary>
public class AdminService : IAdminService
{
    private readonly IUserRepository _users;
    private readonly IRepository<RefreshToken> _refreshTokens;
    private readonly IRepository<TemplateCategory> _templates;
    private readonly IRepository<Category> _categories;
    private readonly IPasswordHasher _hasher;
    private readonly IAppUnitOfWork _uow;
    private readonly IClock _clock;

    public AdminService(
        IUserRepository users,
        IRepository<RefreshToken> refreshTokens,
        IRepository<TemplateCategory> templates,
        IRepository<Category> categories,
        IPasswordHasher hasher,
        IAppUnitOfWork uow,
        IClock clock)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _templates = templates;
        _categories = categories;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<PagedResult<AdminUserDto>> ListUsersAsync(AdminUserQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var q = _users.Query();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToLowerInvariant();
            q = q.Where(u => u.UserName.ToLower().Contains(s)
                          || u.Email.ToLower().Contains(s)
                          || u.UserName.ToLower().Contains(s));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(u => u.CreatedAt).ThenBy(u => u.UserName)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<AdminUserDto>(items.Select(ToDto).ToList(), total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<AdminUserDto> CreateUserAsync(CreateUserRequest request, Guid actorId, CancellationToken ct = default)
    {
        var email = Validation.RequireEmail(request.Email);
        var userName = Validation.RequireUserName(request.UserName);
        var password = Validation.RequirePassword(request.Password);
        if (request.Role is not (UserRole.Admin or UserRole.User))
            throw new AppException("Geçersiz rol.", 400, "validation");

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
            Role = request.Role,
            IsActive = request.IsActive,
            // Admin eklediği kullanıcılar doğrulanmış sayılır.
            IsEmailVerified = true
        };
        await _users.AddAsync(user, ct);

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
        return ToDto(user);
    }

    public async Task<AdminUserDto> UpdateUserAsync(Guid id, UpdateUserRequest request, Guid actorId, CancellationToken ct = default)
    {
        var user = await _users.FindAsync(id, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");
        var userName = Validation.RequireUserName(request.UserName);
        var email = Validation.RequireEmail(request.Email);
        if (request.Role is not (UserRole.Admin or UserRole.User))
            throw new AppException("Geçersiz rol.", 400, "validation");

        if (await _users.EmailExistsAsync(email, id, ct))
            throw new AppException("Bu e-posta adresi zaten kayıtlı.", 409, "validation");
        if (await _users.UserNameExistsAsync(userName, id, ct))
            throw new AppException("Bu kullanıcı adı zaten alınmış.", 409, "validation");

        var isSelf = user.Id == actorId;
        if (isSelf && (request.Role != UserRole.Admin || !request.IsActive))
            throw new AppException("Kendinizin rolünü düşürüp pasife alamazsınız.", 400, "self_guard");

        var wasActiveAdmin = user.Role == UserRole.Admin && user.IsActive;
        var willBeActiveAdmin = request.Role == UserRole.Admin && request.IsActive;

        user.UserName = userName;
        user.UserNameNormalized = userName.ToLowerInvariant();
        user.Email = email;
        user.EmailNormalized = email;
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        if (!request.IsActive)
        {
            // Pasife alınan kullanıcının oturumları kapatılır.
            user.TokenVersion = Guid.NewGuid();
            var active = await _refreshTokens.QueryTracked()
                .Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
            foreach (var t in active) t.RevokedAt = _clock.UtcNow;
        }

        _users.Update(user);

        if (wasActiveAdmin && !willBeActiveAdmin)
        {
            var remaining = await _users.Query().CountAsync(u =>
                u.Id != user.Id && u.Role == UserRole.Admin && u.IsActive, ct);
            if (remaining == 0)
                throw new AppException("Sistemde en az bir aktif admin kalmalı.", 400, "last_admin");
        }

        await _uow.SaveChangesAsync(ct);
        return ToDto(user);
    }

    public async Task<MessageResponse> ResetUserPasswordAsync(Guid id, ResetUserPasswordRequest request, CancellationToken ct = default)
    {
        var user = await _users.FindAsync(id, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");
        var password = Validation.RequirePassword(request.NewPassword);

        user.PasswordHash = _hasher.Hash(password);
        user.TokenVersion = Guid.NewGuid();
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        _users.Update(user);

        var active = await _refreshTokens.QueryTracked()
            .Where(t => t.UserId == user.Id && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = _clock.UtcNow;

        await _uow.SaveChangesAsync(ct);
        return new MessageResponse("Kullanıcının şifresi sıfırlandı, açık oturumları kapatıldı.");
    }

    public async Task DeleteUserAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        if (id == actorId)
            throw new AppException("Kendi hesabınızı silemezsiniz.", 400, "self_guard");

        var user = await _users.FindAsync(id, ct) ?? throw AppException.NotFound("Kullanıcı bulunamadı.");

        if (user.Role == UserRole.Admin && user.IsActive)
        {
            var remaining = await _users.Query().CountAsync(u =>
                u.Id != user.Id && u.Role == UserRole.Admin && u.IsActive, ct);
            if (remaining == 0)
                throw new AppException("Sistemde en az bir aktif admin kalmalı.", 400, "last_admin");
        }

        // Kullanıcının tüm verisi cascade ile silinir.
        _users.Remove(user);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TemplateCategoryDto>> ListTemplateCategoriesAsync(CancellationToken ct = default)
    {
        var list = await _templates.Query().OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        return list.Select(MapTemplate).ToList();
    }

    public async Task<TemplateCategoryDto> CreateTemplateCategoryAsync(SaveCategoryRequest request, CancellationToken ct = default)
    {
        var name = Validation.RequireCategoryName(request.Name);
        await EnsureTemplateNameUniqueAsync(name, null, ct);

        var maxOrder = await _templates.Query().Select(t => (int?)t.SortOrder).MaxAsync(ct) ?? 0;
        var entity = new TemplateCategory
        {
            Name = name,
            Color = Validation.NormalizeColor(request.Color),
            Icon = Validation.TrimTo(request.Icon, 8),
            SortOrder = maxOrder + 1
        };
        await _templates.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        return MapTemplate(entity);
    }

    public async Task<TemplateCategoryDto> UpdateTemplateCategoryAsync(Guid id, SaveCategoryRequest request, CancellationToken ct = default)
    {
        var entity = await _templates.QueryTracked().FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("Kategori bulunamadı.");
        var name = Validation.RequireCategoryName(request.Name);
        await EnsureTemplateNameUniqueAsync(name, id, ct);

        entity.Name = name;
        entity.Color = Validation.NormalizeColor(request.Color);
        entity.Icon = Validation.TrimTo(request.Icon, 8);
        _templates.Update(entity);
        await _uow.SaveChangesAsync(ct);
        return MapTemplate(entity);
    }

    public async Task DeleteTemplateCategoryAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _templates.QueryTracked().FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("Kategori bulunamadı.");
        _templates.Remove(entity);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task EnsureTemplateNameUniqueAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lowered = name.ToLowerInvariant();
        var exists = await _templates.Query().AnyAsync(t =>
            t.Name.ToLower() == lowered && (exceptId == null || t.Id != exceptId), ct);
        if (exists) throw new AppException("Bu isimde bir hazır kategori zaten var.", 400, "validation");
    }

    private static TemplateCategoryDto MapTemplate(TemplateCategory t) =>
        new(t.Id, t.Name, t.Color, t.Icon, t.SortOrder);

    private static AdminUserDto ToDto(User u) =>
        new(u.Id, u.UserName, u.Email, u.Role, u.IsActive, u.IsEmailVerified, u.CreatedAt, u.LastLoginAt, u.LockoutEnd);
}
