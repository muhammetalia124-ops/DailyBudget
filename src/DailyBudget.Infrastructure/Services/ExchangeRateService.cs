using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using DailyBudget.Domain.Constants;
using Microsoft.Extensions.Options;

namespace DailyBudget.Infrastructure.Services;

/// <summary>
/// Güncel altın/döviz fiyatları. API'den gelen cevabı okuyan TEK yer burasıdır.
/// Sonucu CacheMinutes boyunca bellekte tutar, her istekte API çağrılmaz.
/// Adres boşsa veya API hata verirse uygulama çökmez; Success=false döner.
/// </summary>
public class ExchangeRateService : IExchangeRateService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ExchangeApiSettings _settings;
    private readonly IAppLogger _logger;
    private readonly IClock _clock;

    private static readonly SemaphoreSlim Lock = new(1, 1);
    private static ExchangeRateResult? _cached;

    public ExchangeRateService(IHttpClientFactory httpFactory, IOptions<ExchangeApiSettings> settings, IAppLogger logger, IClock clock)
    {
        _httpFactory = httpFactory;
        _settings = settings.Value;
        _logger = logger;
        _clock = clock;
    }

    public async Task<ExchangeRateResult> GetRatesAsync(CancellationToken ct = default)
    {
        var cacheMinutes = _settings.CacheMinutes > 0 ? _settings.CacheMinutes : 30;
        var now = _clock.UtcNow;

        var snapshot = _cached;
        if (snapshot is not null && snapshot.Success && (now - snapshot.FetchedAt) < TimeSpan.FromMinutes(cacheMinutes))
            return snapshot with { FromCache = true };

        await Lock.WaitAsync(ct);
        try
        {
            snapshot = _cached;
            if (snapshot is not null && snapshot.Success && (now - snapshot.FetchedAt) < TimeSpan.FromMinutes(cacheMinutes))
                return snapshot with { FromCache = true };

            if (string.IsNullOrWhiteSpace(_settings.BaseUrl))
            {
                _logger.Warn("ExchangeApi:BaseUrl boş. Güncel kur alınamıyor.");
                return ExchangeRateResult.Failure("Güncel kur alınamadı.", now);
            }

            var prices = await FetchAsync(ct);
            if (prices.Count == 0)
                return ExchangeRateResult.Failure("Güncel kur alınamadı.", now);

            var result = new ExchangeRateResult(true, prices, null, _clock.UtcNow, false);
            _cached = result;
            return result;
        }
        catch (Exception ex)
        {
            _logger.Warn("Döviz API çağrısı başarısız: {Message}", ex.Message);
            // Eski önbellek varsa onu kullanmaya devam et.
            if (snapshot is not null) return snapshot with { FromCache = true, Message = "Güncel kur alınamadı (son bilinen değerler)." };
            return ExchangeRateResult.Failure("Güncel kur alınamadı.", _clock.UtcNow);
        }
        finally
        {
            Lock.Release();
        }
    }

    private async Task<Dictionary<string, decimal>> FetchAsync(CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("ExchangeApi");
        var timeout = _settings.TimeoutSeconds > 0 ? _settings.TimeoutSeconds : 10;
        client.Timeout = TimeSpan.FromSeconds(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, _settings.BaseUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            // API anahtarını bekleyen servisler için iki yaygın başlık birlikte gönderilir.
            request.Headers.TryAddWithoutValidation("X-Api-Key", _settings.ApiKey);
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _settings.ApiKey);
        }

        using var response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.Warn("Döviz API HTTP {Status}.", (int)response.StatusCode);
            return new Dictionary<string, decimal>();
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        return Parse(json);
    }

    /// <summary>
    /// VARSAYILAN CEVAP: { "USD": 35.2, "EUR": 40.1, "GOLD": 3000 }
    /// Değerler 1 birim için TL fiyatıdır (1 gram altın = "GOLD").
    /// Kendi API'ne göre burayı değiştir: aşağıdaki ParseResponse kökünü
    /// (ör. { "data": { ... } } veya dizi hâlinde cevap) kendi yapına uyarlayın.
    /// Türkçe ondalık virgül ("35,2") de desteklenir.
    /// </summary>
    private Dictionary<string, decimal> Parse(string json)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            ReadRoot(doc.RootElement, result);
        }
        catch (JsonException ex)
        {
            _logger.Warn("Döviz API cevabı okunamadı: {Message}", ex.Message);
        }
        return result;
    }

    /* ==== KENDİ API'NE GÖRE BURAYI DEĞİŞTİR ====
       Aşağıdaki metot, kök nesnede (veya "data"/"rates"/"prices" alt nesnesinde)
       "KOD": sayı şeklindeki alanları okur. Dizin şeklinde cevap dönerse
       (ör. [{"code":"USD","value":35.2}]) buraya ilgili kol okuma eklenmelidir. */
    private static void ReadRoot(JsonElement root, Dictionary<string, decimal> result)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var code = GetString(item, "code") ?? GetString(item, "symbol") ?? GetString(item, "currency");
                var value = GetNumber(item, "value") ?? GetNumber(item, "price") ?? GetNumber(item, "rate") ?? GetNumber(item, "buy");
                if (code is not null && value is not null) result[NormalizeCode(code)] = value.Value;
            }
            return;
        }

        if (root.ValueKind != JsonValueKind.Object) return;

        foreach (var key in new[] { "rates", "prices", "data", "values" })
        {
            if (root.TryGetProperty(key, out var inner) && inner.ValueKind == JsonValueKind.Object)
                ReadObject(inner, result);
        }
        ReadObject(root, result);
    }

    private static void ReadObject(JsonElement obj, Dictionary<string, decimal> result)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Number)
            {
                if (prop.Value.TryGetDecimal(out var d) && d > 0)
                    result[NormalizeCode(prop.Name)] = d;
            }
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var parsed = ParseNumber(prop.Value.GetString());
                if (parsed is not null) result[NormalizeCode(prop.Name)] = parsed.Value;
            }
        }
    }

    private static string NormalizeCode(string code) => code.Trim().ToUpperInvariant().Replace(' ', '_');

    private static string? GetString(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static decimal? GetNumber(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)) return d;
        if (v.ValueKind == JsonValueKind.String) return ParseNumber(v.GetString());
        return null;
    }

    private static decimal? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var normalized = text.Trim().Replace(",", ".");
        return decimal.TryParse(normalized, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}
