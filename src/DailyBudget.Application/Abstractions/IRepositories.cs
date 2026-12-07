using DailyBudget.Domain.Entities;

namespace DailyBudget.Application.Abstractions;

/// <summary>
/// Generic depo soyutlaması. Sorgular IQueryable olarak döner; EF Core'a özgü
/// hiçbir tip Application katmanına sızmaz.
/// </summary>
public interface IRepository<T> where T : class
{
    /// <summary>Değişiklik izlemesi kapalı (read-only) sorgu.</summary>
    IQueryable<T> Query();
    /// <summary>Değişiklik izlemesi açık sorgu.</summary>
    IQueryable<T> QueryTracked();
    Task<T?> FindAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    void AddRange(IEnumerable<T> entities);
    void Update(T entity);
    void Remove(T entity);
    void RemoveRange(IEnumerable<T> entities);
}

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> GetByUserNameAsync(string userName, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, Guid? exceptUserId = null, CancellationToken ct = default);
    Task<bool> UserNameExistsAsync(string userName, Guid? exceptUserId = null, CancellationToken ct = default);
    Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default);
}

public interface IVerificationCodeRepository : IRepository<VerificationCode>
{
    Task<VerificationCode?> GetLatestAsync(Guid userId, Domain.Enums.VerificationPurpose purpose, CancellationToken ct = default);
    Task<VerificationCode?> GetByLinkTokenHashAsync(string linkTokenHash, CancellationToken ct = default);
}

public interface IAssetTypeDefinitionRepository : IRepository<AssetTypeDefinition>
{
}
