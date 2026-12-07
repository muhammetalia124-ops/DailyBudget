using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using DailyBudget.Domain.Constants;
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
        var timeout = _settings.TimeoutSeconds > 0 ? _settings.TimeoutSeconds : 45;
        client.Timeout = TimeSpan.FromSeconds(timeout);

        var baseUrl = _settings.BaseUrl.TrimEnd('/');

        // 1. Adım: AutoLoginRequest DTO'su ile JWT Token al
        string? accessToken = null;
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            using var loginReq = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/auto-login");
            loginReq.Headers.TryAddWithoutValidation("X-App-Secret", _settings.ApiKey);
            loginReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            loginReq.Content = JsonContent.Create(new
            {
                email = "dailybudget-system@integrationhub.local",
                username = "dailybudget_system",
                password = _settings.ApiKey
            });

            using var loginRes = await client.SendAsync(loginReq, ct);
            if (!loginRes.IsSuccessStatusCode)
            {
                var err = await loginRes.Content.ReadAsStringAsync(ct);
                _logger.Warn("IntegrationHub auto-login başarısız. HTTP {Status}: {Body}", (int)loginRes.StatusCode, err);
                return new Dictionary<string, decimal>();
            }

            var loginJson = await loginRes.Content.ReadAsStringAsync(ct);
            using var loginDoc = JsonDocument.Parse(loginJson);
            accessToken = GetString(loginDoc.RootElement, "token")
                          ?? GetString(loginDoc.RootElement, "accessToken");
        }

        // 2. Adım: JWT Token ile /api/search/shared-data üzerinden verileri çek
        using var dataReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/search/shared-data");
        dataReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(accessToken))
            dataReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var dataRes = await client.SendAsync(dataReq, ct);
        if (!dataRes.IsSuccessStatusCode)
        {
            var err = await dataRes.Content.ReadAsStringAsync(ct);
            _logger.Warn("IntegrationHub shared-data başarısız. HTTP {Status}: {Body}", (int)dataRes.StatusCode, err);
            return new Dictionary<string, decimal>();
        }

        var json = await dataRes.Content.ReadAsStringAsync(ct);
        return ParseSharedData(json);
    }

    private Dictionary<string, decimal> ParseSharedData(string json)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            JsonElement arrayElement = default;
            if (root.ValueKind == JsonValueKind.Array)
            {
                arrayElement = root;
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var wrapper in new[] { "items", "data", "records", "results" })
                {
                    if (root.TryGetProperty(wrapper, out var inner) && inner.ValueKind == JsonValueKind.Array)
                    {
                        arrayElement = inner;
                        break;
                    }
                }
            }

            if (arrayElement.ValueKind != JsonValueKind.Array) return result;

            foreach (var item in arrayElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                var dataType = GetString(item, "dataType")?.ToLowerInvariant();
                var recordKey = GetString(item, "recordKey")?.Trim();
                var payloadStr = GetString(item, "payloadJson");

                if (string.IsNullOrWhiteSpace(recordKey) || string.IsNullOrWhiteSpace(payloadStr)) continue;

                using var payloadDoc = JsonDocument.Parse(payloadStr);
                var payload = payloadDoc.RootElement;

                if (dataType == "currency")
                {
                    var price = GetNumber(payload, "forexSelling") ?? GetNumber(payload, "forexBuying");
                    if (price is > 0)
                        result[recordKey.ToUpperInvariant()] = price.Value;
                }
                else if (dataType == "gold")
                {
                    var price = GetNumber(payload, "sellingPrice") ?? GetNumber(payload, "unitPrice") ?? GetNumber(payload, "buyingPrice");
                    if (price is > 0)
                    {
                        var mappedKey = MapGoldKey(recordKey);
                        if (mappedKey is not null)
                            result[mappedKey] = price.Value;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("IntegrationHub shared-data ayrıştırılamadı: {Message}", ex.Message);
        }
        return result;
    }

    private static string? MapGoldKey(string recordKey) => recordKey.Trim().ToLowerInvariant() switch
    {
        "gram" => GoldCodes.Gram,
        "has" => GoldCodes.Has,
        "22ayar" => GoldCodes.Ayar22,
        "18ayar" => GoldCodes.Ayar18,
        "14ayar" => GoldCodes.Ayar14,
        "ounce" => GoldCodes.Ounce,
        "quarter" => GoldCodes.Quarter,
        "half" => GoldCodes.Half,
        "full" => GoldCodes.Full,
        "cumhuriyet" => GoldCodes.Cumhuriyet,
        "ata" => GoldCodes.Ata,
        "resat" => GoldCodes.Resat,
        "hamit" => GoldCodes.Hamit,
        "gremse" => GoldCodes.Gremse,
        "ikibucuk" => GoldCodes.IkiBucuk,
        "besli" => GoldCodes.Besli,
        _ => null
    };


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
            if (prop.Value.ValueKind == JsonValueKind.String && decimal.TryParse(prop.Value.GetString()?.Replace(",", "."),
                System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }
}
