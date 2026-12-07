using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Common;
using DailyBudget.Application.Services;
using DailyBudget.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace DailyBudget.Infrastructure.Services;

/// <summary>
/// O isteğin kullanıcısına ait servisleri üretir. Kullanıcı kimliği yalnızca
/// sunucudaki kimlik doğrulamadan (CurrentUserAccessor) alınır; istekten gelen
/// kimliğe güvenilmez. Misafir ve yönetici için kapsam hiç açılmaz.
/// </summary>
public class UserScopeFactory : IUserScopeFactory
{
    private readonly IServiceProvider _root;
    private readonly ICurrentUserAccessor _accessor;

    public UserScopeFactory(IServiceProvider root, ICurrentUserAccessor accessor)
    {
        _root = root;
        _accessor = accessor;
    }

    public IUserScope CreateForCurrentUser()
    {
        var current = _accessor.Current;
        if (current is null) throw AppException.Unauthorized();
        if (current.IsGuest) throw new GuestForbiddenException();
        if (current.Role == UserRole.Admin)
            throw AppException.Forbidden("Yönetici hesabı bütçe verilerine erişemez.");

        return new UserScope(current.Id, _root.CreateScope());
    }

    private sealed class UserScope : IUserScope
    {
        private readonly IServiceScope _scope;

        public UserScope(Guid userId, IServiceScope scope)
        {
            _scope = scope;
            UserId = userId;

            var t = scope.ServiceProvider.GetRequiredService<TransactionService>();
            t.UserId = userId;
            Transactions = t;

            var c = scope.ServiceProvider.GetRequiredService<CategoryService>();
            c.UserId = userId;
            Categories = c;

            var a = scope.ServiceProvider.GetRequiredService<AssetService>();
            a.UserId = userId;
            Assets = a;
        }

        public Guid UserId { get; }
        public ITransactionService Transactions { get; }
        public ICategoryService Categories { get; }
        public IAssetService Assets { get; }

        public async ValueTask DisposeAsync()
        {
            _scope.Dispose();
            await Task.CompletedTask;
        }
    }
}
