using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Infrastructure;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

var portEnv = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portEnv))
    builder.WebHost.UseUrls($"http://0.0.0:{portEnv}");

var userDbConn = builder.Configuration["ConnectionStrings:UserDbConnection"] 
                 ?? Environment.GetEnvironmentVariable("DefaultConnection");
if (!string.IsNullOrWhiteSpace(userDbConn))
    builder.Configuration["ConnectionStrings:DefaultConnection"] = userDbConn;

var signingKey = builder.Configuration["Auth:SigningKey"];
if (!string.IsNullOrWhiteSpace(signingKey))
    builder.Configuration["Jwt:Key"] = signingKey;

builder.Configuration["Jwt:Issuer"] = builder.Configuration["Auth:Issuer"] ?? "DailyBudget";
builder.Configuration["Jwt:Audience"] = builder.Configuration["Auth:Audience"] ?? "DailyBudget";
builder.Configuration["Jwt:AccessTokenMinutes"] = builder.Configuration["Auth:AccessTokenMinutes"] ?? "30";
builder.Configuration["Jwt:RefreshTokenDays"] = builder.Configuration["Auth:RefreshTokenDays"] ?? "30";

var adminEmail = builder.Configuration["AdminBootstrap:Email"];
if (!string.IsNullOrWhiteSpace(adminEmail))
    builder.Configuration["AdminSeed:Email"] = adminEmail;

builder.Configuration["AdminSeed:UserName"] = builder.Configuration["AdminBootstrap:UserName"] ?? "admin";

var adminPass = builder.Configuration["AdminBootstrap:Password"];
if (!string.IsNullOrWhiteSpace(adminPass))
    builder.Configuration["AdminSeed:Password"] = adminPass;

var marketUrl = builder.Configuration["MarketDataApi:BaseUrl"];
if (!string.IsNullOrWhiteSpace(marketUrl))
    builder.Configuration["ExchangeApi:BaseUrl"] = marketUrl;

builder.Configuration["ExchangeApi:ApiKey"] = builder.Configuration["MarketDataApi:ApiKey"] ?? "";
builder.Configuration["ExchangeApi:TimeoutSeconds"] = builder.Configuration["MarketDataApi:TimeoutSeconds"] ?? "10";
builder.Configuration["ExchangeApi:CacheMinutes"] = builder.Configuration["MarketDataApi:CacheMinutes"] ?? "30";

var codeMin = builder.Configuration["EmailSettings:VerificationCodeMinutes"];
if (!string.IsNullOrWhiteSpace(codeMin))
    builder.Configuration["EmailSettings:CodeMinutes"] = codeMin;

var jwtConfig = builder.Configuration.GetSection("Jwt");
if (string.IsNullOrWhiteSpace(jwtConfig["Key"]))
{
    var generated = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    builder.Configuration["Jwt:Key"] = generated;
    Console.WriteLine("[UYARI] Jwt:Key ayarlanmadı. Geçici anahtar üretildi.");
}
builder.Services.Configure<AdminSeedSettings>(builder.Configuration.GetSection("AdminSeed"));
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.Configure<ExchangeApiSettings>(builder.Configuration.GetSection("ExchangeApi"));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUserAccessor>();
builder.Services.AddScoped<ICurrentUserAccessor>(sp => sp.GetRequiredService<CurrentUserAccessor>());
builder.Services.AddJwtAuthentication(builder.Configuration);

builder.Services.AddAuthorization();
builder.Services.AddControllers()
    .AddJsonOptions(o =>
        o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddOpenApi();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseMiddleware<CurrentUserMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html");

try
{
    await DatabaseInitializer.InitializeAsync(app.Services);
    await AdminSeeder.SeedAsync(app.Services);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Veritabanı başlatma hatası. AppDbContext bağlantı adresini (DefaultConnection) kontrol edin.");
}

app.Run();
