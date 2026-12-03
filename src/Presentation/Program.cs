using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using System.IdentityModel.Tokens.Jwt;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.Exceptions;
using DailyBudget.Infrastructure;
using DailyBudget.Infrastructure.Persistence;
using DailyBudget.Presentation.Endpoints;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var useRenderForwardedHeaders = builder.Environment.IsProduction() &&
                                builder.Configuration.GetValue<bool>("RENDER");

var signingKey = builder.Configuration["Auth:SigningKey"];
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
{
    throw new InvalidOperationException("Set Auth:SigningKey to a secret of at least 32 bytes.");
}

builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
if (useRenderForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "dailybudget_csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsProduction()
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 12,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Auth:Issuer"] ?? "DailyBudget",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Auth:Audience"] ?? "DailyBudgetUsers",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.Request.Cookies.TryGetValue(CookieNames.Access, out var token))
                {
                    context.Token = token;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var subject = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                var role = context.Principal?.FindFirstValue(ClaimTypes.Role);
                if (subject is null || role is null)
                {
                    context.Fail("Invalid session.");
                    return;
                }

                var authService = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                if (await authService.FindUserAsync(subject, role, context.HttpContext.RequestAborted) is null)
                {
                    context.Fail("Session is no longer active.");
                }
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("User", policy => policy.RequireAuthenticatedUser().RequireRole("User"));
    options.AddPolicy("BudgetOwner", policy => policy.RequireAuthenticatedUser().RequireRole("User", "Admin"));
    options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser().RequireRole("Admin"));
});

var app = builder.Build();

if (useRenderForwardedHeaders)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiErrors");
    if (exception is AppException appException)
    {
        context.Response.StatusCode = appException.StatusCode;
        await context.Response.WriteAsJsonAsync(new { error = appException.Code, message = appException.Message });
        return;
    }

    if (exception is HttpRequestException httpException)
    {
        logger.LogError(httpException, "An external service request failed.");
        context.Response.StatusCode = StatusCodes.Status502BadGateway;
        await context.Response.WriteAsJsonAsync(new { error = "service_unavailable", message = "Dış hizmete şu an ulaşılamıyor." });
        return;
    }

    logger.LogError(exception, "An unhandled API error occurred.");
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = "server_error", message = "İşlem tamamlanamadı." });
}));

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var isUnsafeApiRequest = context.Request.Path.StartsWithSegments("/api") &&
                             context.Request.Method is not ("GET" or "HEAD" or "OPTIONS");
    var hasSessionCookie = context.Request.Cookies.ContainsKey(CookieNames.Access) ||
                           context.Request.Cookies.ContainsKey(CookieNames.Refresh);
    if (isUnsafeApiRequest && hasSessionCookie)
    {
        try
        {
            await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                error = "csrf_validation_failed",
                message = "Güvenlik anahtarı yenilendi. Sayfayı yenileyip tekrar dene."
            });
            return;
        }
    }
    await next();
});
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapAuthEndpoints();
app.MapBudgetEndpoints();
app.MapAdminEndpoints();
app.MapFallbackToFile("index.html");

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>()
        .InitializeAsync(CancellationToken.None);
}

await app.RunAsync();

public partial class Program { }
