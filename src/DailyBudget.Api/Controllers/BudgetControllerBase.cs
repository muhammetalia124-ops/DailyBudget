using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace DailyBudget.Api.Controllers;

/// <summary>
/// Bütçe verileri için ortak taban. Misafir ise örnek veri sağlayıcısına, normal
/// kullanıcı ise kendi kapsamındaki servislere yönlendirir. Admin erişemez.
/// </summary>
public abstract class BudgetControllerBase : ControllerBase
{
    protected readonly CurrentUserAccessor Accessor;
    protected readonly IUserScopeFactory ScopeFactory;
    protected readonly IGuestDataProvider GuestData;

    protected BudgetControllerBase(CurrentUserAccessor accessor, IUserScopeFactory scopeFactory, IGuestDataProvider guestData)
    {
        Accessor = accessor;
        ScopeFactory = scopeFactory;
        GuestData = guestData;
    }

    protected bool IsGuest => Accessor.Current?.IsGuest == true;

    /// <summary>Yazma işlemleri: misafir engellenir (sunucu tarafı).</summary>
    protected IUserScope RequireWritableScope()
    {
        AccessGuard.RequireUser(Accessor);
        return ScopeFactory.CreateForCurrentUser();
    }

    /// <summary>Okuma işlemleri: misafir örnek veri görür.</summary>
    protected void EnsureReadable() => AccessGuard.RequireUserOrGuest(Accessor);
}
