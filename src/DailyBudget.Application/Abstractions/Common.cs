using DailyBudget.Application.DTOs;

namespace DailyBudget.Application.Abstractions;

public interface IAppUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<System.Data.IDbTransaction> BeginTransactionAsync(CancellationToken ct = default);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly Today { get; }
}

public interface ICurrentUserAccessor
{
    CurrentUser? Current { get; }
}

/// <summary>
/// Kullanıcıya bağlı veriler için servis fabrikası (Onion: iç katman arayüzü,
/// implementasyon dış katmanda). Kullanıcı kimliği her zaman sunucuda,
/// giriş belirtecinden alınır; istek gövdesinden gelen kimliğe güvenilmez.
/// </summary>
public interface IUserScopeFactory
{
    /// <summary>Giriş yapmış normal kullanıcı için kapsam oluşturur. Misafir/admin/anonim için fırlatır.</summary>
    IUserScope CreateForCurrentUser();
}

public interface IUserScope : IAsyncDisposable
{
    Guid UserId { get; }
    ITransactionService Transactions { get; }
    ICategoryService Categories { get; }
    IAssetService Assets { get; }
}
