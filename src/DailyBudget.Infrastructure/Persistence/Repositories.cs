using System.Linq.Expressions;
using DailyBudget.Application.Abstractions;
using DailyBudget.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DailyBudget.Infrastructure.Persistence;

public class Repository<T> : IRepository<T> where T : class
{
    protected readonly AppDbContext Db;
    protected readonly DbSet<T> Set;

    public Repository(AppDbContext db)
    {
        Db = db;
        Set = db.Set<T>();
    }

    public IQueryable<T> Query() => Set.AsNoTracking();
    public IQueryable<T> QueryTracked() => Set.AsTracking();
    public Task<T?> FindAsync(Guid id, CancellationToken ct = default) => Set.FindAsync([id], ct).AsTask();
    public async Task AddAsync(T entity, CancellationToken ct = default) => await Set.AddAsync(entity, ct);
    public void AddRange(IEnumerable<T> entities) => Set.AddRange(entities);
    public void Update(T entity) => Set.Update(entity);
    public void Remove(T entity) => Set.Remove(entity);
    public void RemoveRange(IEnumerable<T> entities) => Set.RemoveRange(entities);
}

public class UserRepository : Repository<User>, IUserRepository
{
    public UserRepository(AppDbContext db) : base(db) { }

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
        => Normalize(email) is { Length: > 0 } e ? Set.FirstOrDefaultAsync(u => u.EmailNormalized == e, ct) : Task.FromResult<User?>(null);

    public Task<User?> GetByUserNameAsync(string userName, CancellationToken ct = default)
        => Normalize(userName) is { Length: > 0 } u ? Set.FirstOrDefaultAsync(x => x.UserNameNormalized == u, ct) : Task.FromResult<User?>(null);

    public Task<bool> EmailExistsAsync(string email, Guid? exceptUserId = null, CancellationToken ct = default)
    {
        var e = Normalize(email);
        return Set.AnyAsync(u => u.EmailNormalized == e && (exceptUserId == null || u.Id != exceptUserId), ct);
    }

    public Task<bool> UserNameExistsAsync(string userName, Guid? exceptUserId = null, CancellationToken ct = default)
    {
        var u = Normalize(userName);
        return Set.AnyAsync(x => x.UserNameNormalized == u && (exceptUserId == null || x.Id != exceptUserId), ct);
    }

    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default)
        => Set.FirstOrDefaultAsync(u => u.RefreshTokens.Any(r => r.TokenHash == tokenHash), ct);

    private static string Normalize(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant();
}

public class VerificationCodeRepository : Repository<VerificationCode>, IVerificationCodeRepository
{
    public VerificationCodeRepository(AppDbContext db) : base(db) { }

    public Task<VerificationCode?> GetLatestAsync(Guid userId, Domain.Enums.VerificationPurpose purpose, CancellationToken ct = default)
        => Set.Where(v => v.UserId == userId && v.Purpose == purpose)
              .OrderByDescending(v => v.CreatedAt)
              .FirstOrDefaultAsync(ct);

    public Task<VerificationCode?> GetByLinkTokenHashAsync(string linkTokenHash, CancellationToken ct = default)
        => Set.FirstOrDefaultAsync(v => v.LinkTokenHash == linkTokenHash, ct);
}

public class AssetTypeDefinitionRepository : Repository<AssetTypeDefinition>, IAssetTypeDefinitionRepository
{
    public AssetTypeDefinitionRepository(AppDbContext db) : base(db) { }
}
