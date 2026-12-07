using System.Net.Http.Headers;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace DailyBudget.Infrastructure.Services;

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

            var prices = await FetchFromIntegrationHubAsync(ct);
            if (prices.Count == 0)
                return ExchangeRateResult.Failure("Güncel kur alınamadı.", now);

            var result = new ExchangeRateResult(true, prices, null, _clock.UtcNow, false);
            _cached = result;
            return result;
        }
        catch (Exception ex)
        {
            _logger.Warn("IntegrationHub kur çağrısı başarısız: {Message}", ex.Message);
            if (snapshot is not null)
                return snapshot with { FromCache = true, Message = "Güncel kur alınamadı (son bilinen değerler)." };
            return ExchangeRateResult.Failure("Güncel kur alınamadı.", _clock.UtcNow);
        }
        finally
        {
            Lock.Release();
        }
    }

    private async Task<Dictionary<string, decimal>> FetchFromIntegrationHubAsync(CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("ExchangeApi");
        var timeout = _settings.TimeoutSeconds > 0 ? _settings.TimeoutSeconds : 45; // Render uyku süresi için 45 sn
        client.Timeout = TimeSpan.FromSeconds(timeout);

        var baseUrl = _settings.BaseUrl.TrimEnd('/');

        // 1. Adım: X-App-Secret ile JWT Access Token al
        string? accessToken = null;
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            using var loginReq = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/auto-login");
            loginReq.Headers.TryAddWithoutValidation("X-App-Secret", _settings.ApiKey);
            loginReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var loginRes = await client.SendAsync(loginReq, ct);
            if (!loginRes.IsSuccessStatusCode)
            {
                _logger.Warn("IntegrationHub auto-login başarısız. HTTP {Status}", (int)loginRes.StatusCode);
                return new Dictionary<string, decimal>();
            }

            var loginJson = await loginRes.Content.ReadAsStringAsync(ct);
            using var loginDoc = JsonDocument.Parse(loginJson);
            accessToken = GetString(loginDoc.RootElement, "accessToken")
                          ?? GetString(loginDoc.RootElement, "token");
        }

        // 2. Adım: JWT Token ile /api/search/shared-data üzerinden kurları çek
        using var dataReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/search/shared-data");
        dataReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(accessToken))
            dataReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var dataRes = await client.SendAsync(dataReq, ct);
        if (!dataRes.IsSuccessStatusCode)
        {
            _logger.Warn("IntegrationHub shared-data başarısız. HTTP {Status}", (int)dataRes.StatusCode);
            return new Dictionary<string, decimal>();
        }

        var json = await dataRes.Content.ReadAsStringAsync(ct);
        return Parse(json);
    }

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
            _logger.Warn("IntegrationHub cevabı okunamadı: {Message}", ex.Message);
        }
        return result;
    }

    private static void ReadRoot(JsonElement root, Dictionary<string, decimal> result)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                // IntegrationHub SharedApiData kayıt yapısı
                var key = GetString(item, "key") ?? GetString(item, "code") ?? GetString(item, "symbol") ?? GetString(item, "currency");
                var val = GetNumber(item, "value") ?? GetNumber(item, "price") ?? GetNumber(item, "rate") ?? GetNumber(item, "selling");

                if (key is not null && val is > 0)
                {
                    result[NormalizeCode(key)] = val.Value;
                }
                else if (item.TryGetProperty("data", out var dataProp) || item.TryGetProperty("payload", out dataProp))
                {
                    if (dataProp.ValueKind == JsonValueKind.String)
                    {
                        using var innerDoc = JsonDocument.Parse(dataProp.GetString()!);
                        ReadRoot(innerDoc.RootElement, result);
                    }
                    else
                    {
                        ReadRoot(dataProp, result);
                    }
                }
            }
            return;
        }

        if (root.ValueKind != JsonValueKind.Object) return;

        foreach (var wrapper in new[] { "items", "data", "rates", "prices", "values" })
        {
            if (root.TryGetProperty(wrapper, out var inner))
                ReadRoot(inner, result);
        }

        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDecimal(out var d) && d > 0)
                result[NormalizeCode(prop.Name)] = d;
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var parsed = ParseNumber(prop.Value.GetString());
                if (parsed is > 0) result[NormalizeCode(prop.Name)] = parsed.Value;
            }
        }
    }

    private static string NormalizeCode(string code)
    {
        var c = code.Trim().ToUpperInvariant().Replace(' ', '_').Replace('-', '_');
        return c switch
        {
            "GRAM_ALTIN" or "GRA" => "GOLD",
            "CEYREK_ALTIN" or "CEYREKALTIN" => "GOLD_CEYREK",
            "YARIM_ALTIN" or "YARIMALTIN" => "GOLD_YARIM",
            "TAM_ALTIN" or "TAMALTIN" => "GOLD_TAM",
            "ATA_ALTIN" or "CUMHURIYET_ALTINI" => "GOLD_ATA",
            "RESAT_ALTIN" => "GOLD_RESAT",
            _ => c
        };
    }

    private static string? GetString(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                return prop.Value.GetString();
        return null;
    }

    private static decimal? GetNumber(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (!string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDecimal(out var d)) return d;
            if (prop.Value.ValueKind == JsonValueKind.String) return ParseNumber(prop.Value.GetString());
        }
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
