using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace DailyBudget.Api.Auth;

/// <summary>
/// Giriş yapmış kullanıcıyı yalnızca doğrulanmış JWT'den çözer. Her istekte
/// kullanıcının veritabanındaki rolü, aktifliği ve token sürümü kontrol edilir;
/// böylece pasife alınan ya da şifresi değiştirilen kullanıcının token'ı anında geçersiz olur.
/// </summary>
public class CurrentUserAccessor : ICurrentUserAccessor
{
    private static readonly string GuestHeader = "X-Guest-Mode";

    private readonly IHttpContextAccessor _http;
    private readonly AppDbContext _db;
    private CurrentUser? _current;
    private bool _resolved;

    public CurrentUserAccessor(IHttpContextAccessor http, AppDbContext db)
    {
        _http = http;
        _db = db;
    }

    public CurrentUser? Current => _resolved ? _current : throw new InvalidOperationException(
        "CurrentUser erişilmeden önce ResolveAsync çağrılmalıdır.");

    public async Task ResolveAsync(CancellationToken ct = default)
    {
        if (_resolved) return;
        _resolved = true;

        var context = _http.HttpContext;
        if (context is null) { _current = null; return; }

        var principal = context.User;
        if (principal?.Identity?.IsAuthenticated == true)
        {
            var idClaim = principal.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                          ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var verClaim = principal.FindFirstValue("token_version");

            if (!Guid.TryParse(idClaim, out var userId) || !Guid.TryParse(verClaim, out var tokenVersion))
            {
                _current = null;
                return;
            }

            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null || !user.IsActive || user.TokenVersion != tokenVersion)
            {
                _current = null;
                return;
            }

            _current = new CurrentUser(user.Id, user.UserName, user.Email, user.Role, false, user.TokenVersion);
            return;
        }

        if (string.Equals(context.Request.Headers[GuestHeader].ToString(), "1", StringComparison.Ordinal))
        {
            _current = CurrentUser.Guest;
            return;
        }

        if (string.Equals(context.Request.Query["guest"].ToString(), "1", StringComparison.Ordinal))
        {
            _current = CurrentUser.Guest;
            return;
        }

        _current = null;
    }
}

public static class AuthExtensions
{
    public const string GuestPolicy = "GuestPolicy";

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection("Jwt").Get<Application.Abstractions.JwtSettings>() ?? new JwtSettings();
        if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
            throw new InvalidOperationException("Jwt:Key en az 32 karakter olmalıdır. appsettings.json içindeki Jwt bölümünü kontrol edin.");

        JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = !string.IsNullOrWhiteSpace(jwt.Issuer),
                    ValidateAudience = !string.IsNullOrWhiteSpace(jwt.Audience),
                    ValidateLifetime = true, // access token süresi dolunca 401 döner; istemci refresh ile sessizce yeniler
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    NameClaimType = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub,
                    // JWT'de rol claim'i tam URI adıyla yazılır (ClaimTypes.Role); gelen claim'ler eşlenmediği için
                    // rol doğrulamasının aynı adı kullanması gerekir.
                    RoleClaimType = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role",
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy("UserOnly", p => p.RequireAuthenticatedUser().RequireRole("User"));
            options.AddPolicy("AdminOnly", p => p.RequireAuthenticatedUser().RequireRole("Admin"));
        });

        return services;
    }
}
