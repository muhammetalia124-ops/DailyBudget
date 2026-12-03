using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DailyBudget.Application.Abstractions;
using DailyBudget.Application.DTOs;
using DailyBudget.Application.Exceptions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace DailyBudget.Infrastructure.Services;

public sealed class MarketDataService(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    IConfiguration configuration) : IMarketDataService
{
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static readonly TimeSpan QuoteFreshLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan QuoteStaleLifetime = TimeSpan.FromHours(24);
    private const string GuestTokenCacheKey = "market-data:guest-token";
    private const string CatalogCacheKey = "market-data:catalog";

    public async Task<MarketCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CatalogCacheKey, out MarketCatalogDto? cached) && cached is not null)
        {
            return cached;
        }

        var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(GetBaseUrl(), "api/search/init"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetGuestTokenAsync(cancellationToken));
        using var response = await SendAsync(client, request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

        var currencies = new List<MarketOptionDto>();
        var goldTypes = new List<MarketOptionDto>();
        if (!document.RootElement.TryGetProperty("categories", out var categories) ||
            categories.ValueKind != JsonValueKind.Array)
        {
            throw new AppException(502, "market_catalog_invalid", "Fiyat hizmeti geçersiz liste döndürdü.");
        }

        foreach (var category in categories.EnumerateArray())
        {
            var serviceType = ReadString(category, "serviceType");
            if (!category.TryGetProperty("subCategories", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var destination = serviceType switch
            {
                "currency" => currencies,
                "gold" => goldTypes,
                _ => null
            };
            if (destination is null)
            {
                continue;
            }

            foreach (var item in items.EnumerateArray())
            {
                var key = ReadString(item, "key");
                var name = ReadString(item, "displayName");
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(name))
                {
                    destination.Add(new MarketOptionDto(key, name));
                }
            }
        }

        if (currencies.Count == 0 || goldTypes.Count == 0)
        {
            throw new AppException(502, "market_catalog_incomplete", "Fiyat hizmeti döviz veya altın listesini eksik döndürdü.");
        }

        currencies.Add(new MarketOptionDto("TRY", "Türk lirası"));
        var catalog = new MarketCatalogDto(
            currencies.DistinctBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToArray(),
            goldTypes.DistinctBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToArray());
        cache.Set(CatalogCacheKey, catalog, TimeSpan.FromHours(1));
        return catalog;
    }

    public async Task<MarketQuoteDto> GetQuoteAsync(
        string type,
        string item,
        string targetCurrency,
        CancellationToken cancellationToken)
    {
        type = type.Trim().ToLowerInvariant();
        item = item.Trim();
        targetCurrency = targetCurrency.Trim().ToUpperInvariant();
        if (type is not ("currency" or "gold") || string.IsNullOrWhiteSpace(item))
        {
            throw new AppException(400, "invalid_market_request", "Geçerli bir para birimi veya altın türü seç.");
        }

        var cacheKey = $"market-data:quote:{type}:{item.ToUpperInvariant()}:{targetCurrency}";
        if (cache.TryGetValue(cacheKey, out MarketQuoteDto? fresh) && fresh is not null)
        {
            return fresh;
        }

        try
        {
            var quote = await FetchQuoteAsync(type, item, targetCurrency, cancellationToken);
            cache.Set(cacheKey, quote, QuoteFreshLifetime);
            cache.Set($"{cacheKey}:stale", quote, QuoteStaleLifetime);
            return quote;
        }
        catch (HttpRequestException)
        {
            return GetStaleQuote(cacheKey);
        }
        catch (TaskCanceledException)
        {
            return GetStaleQuote(cacheKey);
        }
        catch (JsonException)
        {
            return GetStaleQuote(cacheKey);
        }
        catch (AppException exception) when (exception.StatusCode >= 500)
        {
            return GetStaleQuote(cacheKey);
        }
    }

    public async Task<bool> IsSupportedCurrencyAsync(string currencyCode, CancellationToken cancellationToken)
    {
        var catalog = await GetCatalogAsync(cancellationToken);
        return catalog.Currencies.Any(x => string.Equals(x.Key, currencyCode, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<MarketQuoteDto> FetchQuoteAsync(
        string type,
        string item,
        string targetCurrency,
        CancellationToken cancellationToken)
    {
        var catalog = await GetCatalogAsync(cancellationToken);
        var supported = type == "currency"
            ? catalog.Currencies.Any(x => string.Equals(x.Key, item, StringComparison.OrdinalIgnoreCase))
            : catalog.GoldTypes.Any(x => string.Equals(x.Key, item, StringComparison.OrdinalIgnoreCase));
        if (!supported)
        {
            throw new AppException(400, "unsupported_market_item", "Bu para birimi veya altın türü desteklenmiyor.");
        }

        if (!catalog.Currencies.Any(x => string.Equals(x.Key, targetCurrency, StringComparison.OrdinalIgnoreCase)))
        {
            throw new AppException(400, "unsupported_currency", "Seçilen gösterim para birimi desteklenmiyor.");
        }

        if (type == "currency" && string.Equals(item, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return new MarketQuoteDto(type, item, 1m, targetCurrency, DateTimeOffset.UtcNow, false, "Aynı para birimi.");
        }

        var amount = type == "gold"
            ? await CalculateAsync(new CalculateInput("gold", item, "1", "to-tl", null, null, "1"), cancellationToken)
            : await ConvertCurrencyAsync(item, targetCurrency, cancellationToken);
        var result = type == "gold" && !string.Equals(targetCurrency, "TRY", StringComparison.OrdinalIgnoreCase)
            ? await ConvertAmountAsync("TRY", targetCurrency, amount.Value, cancellationToken)
            : amount.Value;

        return new MarketQuoteDto(type, item, result, targetCurrency, DateTimeOffset.UtcNow, false, amount.Detail);
    }

    private async Task<(decimal Value, string? Detail)> ConvertCurrencyAsync(
        string sourceCurrency,
        string targetCurrency,
        CancellationToken cancellationToken)
    {
        var result = await ConvertAmountAsync(sourceCurrency, targetCurrency, 1m, cancellationToken);
        return (result, $"1 {sourceCurrency.ToUpperInvariant()} → {result.ToString("0.####", CultureInfo.InvariantCulture)} {targetCurrency}");
    }

    private async Task<decimal> ConvertAmountAsync(
        string sourceCurrency,
        string targetCurrency,
        decimal amount,
        CancellationToken cancellationToken)
    {
        if (string.Equals(sourceCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return amount;
        }

        var subCategory = string.Equals(sourceCurrency, "TRY", StringComparison.OrdinalIgnoreCase)
            ? targetCurrency
            : sourceCurrency;
        var result = await CalculateAsync(new CalculateInput(
            "currency", subCategory, amount.ToString(CultureInfo.InvariantCulture), null,
            sourceCurrency, targetCurrency, null), cancellationToken);
        return result.Value;
    }

    private async Task<(decimal Value, string? Detail)> CalculateAsync(CalculateInput input, CancellationToken cancellationToken)
    {
        var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(GetBaseUrl(), "api/search/calculate"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetGuestTokenAsync(cancellationToken));
        request.Content = JsonContent.Create(new
        {
            serviceType = input.ServiceType,
            subCategory = input.SubCategory,
            inputValue = input.InputValue,
            direction = input.Direction,
            sourceCurrency = input.SourceCurrency,
            targetCurrency = input.TargetCurrency,
            quantity = input.Quantity
        });

        using var response = await SendAsync(client, request, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
        {
            var message = ReadString(root, "message");
            throw new AppException(502, "market_calculation_failed",
                string.IsNullOrWhiteSpace(message) ? "Fiyat hizmeti hesaplama yapamadı." : message);
        }

        var resultText = ReadString(root, "resultValue");
        if (!decimal.TryParse(resultText, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
        {
            throw new AppException(502, "market_result_invalid", "Fiyat hizmeti geçersiz bir tutar döndürdü.");
        }
        return (value, ReadString(root, "rawDetail"));
    }

    private async Task<string> GetGuestTokenAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(GuestTokenCacheKey, out GuestToken? cached) && cached is not null &&
            cached.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return cached.Value;
        }

        await TokenLock.WaitAsync(cancellationToken);
        try
        {
            if (cache.TryGetValue(GuestTokenCacheKey, out cached) && cached is not null &&
                cached.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            {
                return cached.Value;
            }

            var client = CreateClient();
            using var response = await client.PostAsync(new Uri(GetBaseUrl(), "api/auth/guest"), null, cancellationToken);
            response.EnsureSuccessStatusCode();
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var token = ReadString(document.RootElement, "token");
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new AppException(502, "market_guest_login_failed", "Fiyat hizmetinden geçici erişim alınamadı.");
            }

            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(55);
            var expiryText = ReadString(document.RootElement, "expiresAt");
            if (DateTimeOffset.TryParse(expiryText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                expiresAt = parsed;
            }
            cache.Set(GuestTokenCacheKey, new GuestToken(token, expiresAt), expiresAt - DateTimeOffset.UtcNow);
            return token;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            response.Dispose();
            throw new AppException(502, "market_service_unavailable", "Fiyat hizmetine şu an ulaşılamıyor.");
        }
        return response;
    }

    private MarketQuoteDto GetStaleQuote(string cacheKey)
    {
        if (cache.TryGetValue($"{cacheKey}:stale", out MarketQuoteDto? stale) && stale is not null)
        {
            return stale with { IsStale = true };
        }

        throw new AppException(502, "market_service_unavailable", "Güncel fiyat alınamadı ve eski fiyat bulunmuyor.");
    }

    private HttpClient CreateClient() => httpClientFactory.CreateClient("MarketData");

    private Uri GetBaseUrl()
    {
        var value = configuration["MarketDataApi:BaseUrl"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http"))
        {
            throw new InvalidOperationException("MarketDataApi:BaseUrl must be an absolute HTTP(S) URL.");
        }
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    private static string ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private sealed record GuestToken(string Value, DateTimeOffset ExpiresAt);
    private sealed record CalculateInput(
        string ServiceType, string SubCategory, string InputValue, string? Direction,
        string? SourceCurrency, string? TargetCurrency, string? Quantity);
}
