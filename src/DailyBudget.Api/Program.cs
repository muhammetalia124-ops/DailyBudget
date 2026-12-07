using DailyBudget.Api.Auth;
using DailyBudget.Api.Middleware;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Infrastructure;
using DailyBudget.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render ücretsiz plan gibi ortamlarda genelde sadece PORT sağlanır; localde ise
// launchSettings kullanılır. PORT tanımlıysa onu dinle.
var portEnv = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portEnv))
    builder.WebHost.UseUrls($"http://0.0.0.0:{portEnv}");

// Ortam değişkenle bağlantı adresi verilebilsin: DefaultConnection (ConnectionStrings__DefaultConnection da desteklenir)
var envConnection = Environment.GetEnvironmentVariable("DefaultConnection");
if (!string.IsNullOrWhiteSpace(envConnection))
    builder.Configuration["ConnectionStrings:DefaultConnection"] = envConnection;

// ==== AYARLAR ====
var jwtConfig = builder.Configuration.GetSection("Jwt");
if (string.IsNullOrWhiteSpace(jwtConfig["Key"]))
{
    var generated = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
    builder.Configuration["Jwt:Key"] = generated;
    Console.WriteLine("[UYARI] Jwt:Key ayarlanmadı. Geçici anahtar üretildi; " +
                      "canlıda mutlaka Jwt__Key ortam değişkeni ile sabit bir anahtar verin " +
                      "(ör. açıklama dosyasındaki README).");
}
builder.Services.Configure<AdminSeedSettings>(builder.Configuration.GetSection("AdminSeed"));
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.Configure<ExchangeApiSettings>(builder.Configuration.GetSection("ExchangeApi"));

// ==== KATMANLAR ====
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
    // Render gibi ters vekillerin IP'leri önceden bilinmediği için bilinen vekil kısıtlaması kaldırılır.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Basit güvenlik başlıkları (frontend satır içi stil kullanmaz, harici CDN Chart.js kullanır)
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

// HTTPS yönlendirmesi yalnızca HTTPS portu açıkken yapılır (local http profili ve Render uyumlu).
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
// Kimlik doğrulamadan SONRA çalışır: JWT bu aşamada çözülmüş olur.
app.UseMiddleware<CurrentUserMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html");

// ==== VERİTABANI: tabloları otomatik kur, seed ====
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
