using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.RouteIntelligence;

namespace RidePlanner.Infrastructure.RouteIntelligence;

public sealed class OpenMeteoElevationService : IElevationService
{
    private readonly HttpClient _httpClient;
    private readonly ElevationSettings _settings;
    private readonly IMemoryCache _cache;
    private readonly ILogger<OpenMeteoElevationService> _logger;

    public OpenMeteoElevationService(
        HttpClient httpClient,
        IOptions<RouteIntelligenceSettings> settings,
        IMemoryCache cache,
        ILogger<OpenMeteoElevationService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value.Elevation;
        _cache = cache;
        _logger = logger;
    }

    public async Task<ElevationQueryResult> GetElevationsMetersAsync(
        IReadOnlyList<ElevationSamplePoint> points,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled)
        {
            return new ElevationQueryResult(false, [], "Elevation intelligence is disabled.");
        }

        if (points.Count == 0)
        {
            return new ElevationQueryResult(false, [], "No coordinates provided for elevation lookup.");
        }

        if (points.Count > Math.Max(1, _settings.MaxSamplePoints))
        {
            return new ElevationQueryResult(
                false,
                [],
                $"Too many sample points ({points.Count}). Maximum allowed is {_settings.MaxSamplePoints}.");
        }

        var cacheKey = BuildCacheKey(points);
        if (_cache.TryGetValue(cacheKey, out ElevationQueryResult? cached) && cached is not null)
        {
            return cached;
        }

        var latitudes = string.Join(",", points.Select(p => p.Latitude.ToString("F5", CultureInfo.InvariantCulture)));
        var longitudes = string.Join(",", points.Select(p => p.Longitude.ToString("F5", CultureInfo.InvariantCulture)));
        var url = $"{_settings.BaseUrl.TrimEnd('/')}/elevation?latitude={latitudes}&longitude={longitudes}";

        var json = await SendWithSingleRetryAsync(url, cancellationToken);
        if (json is null)
        {
            return new ElevationQueryResult(false, [], "Elevation data is temporarily unavailable.");
        }

        try
        {
            var elevations = ParseElevations(json, points.Count);
            if (elevations is null)
            {
                _logger.LogWarning("Open-Meteo elevation returned unexpected payload length for {Count} points.", points.Count);
                return new ElevationQueryResult(false, [], "Elevation response was incomplete.");
            }

            var result = new ElevationQueryResult(true, elevations);
            _cache.Set(
                cacheKey,
                result,
                TimeSpan.FromMinutes(Math.Max(1, _settings.CacheMinutes)));

            return result;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse Open-Meteo elevation response.");
            return new ElevationQueryResult(false, [], "Elevation data could not be parsed.");
        }
    }

    private async Task<string?> SendWithSingleRetryAsync(string url, CancellationToken cancellationToken)
    {
        var timeoutSeconds = Math.Max(1, _settings.TimeoutSeconds);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                using var response = await _httpClient.GetAsync(url, timeoutCts.Token);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsStringAsync(timeoutCts.Token);
                }

                var isTransient = (int)response.StatusCode >= 500 || (int)response.StatusCode == 429;
                _logger.LogWarning(
                    "Open-Meteo elevation returned HTTP {StatusCode} (attempt {Attempt}).",
                    (int)response.StatusCode,
                    attempt + 1);

                if (!isTransient || attempt == 1)
                {
                    return null;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Open-Meteo elevation timed out after {TimeoutSeconds}s (attempt {Attempt}).", timeoutSeconds, attempt + 1);
                if (attempt == 1) return null;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Open-Meteo elevation transport failure (attempt {Attempt}).", attempt + 1);
                if (attempt == 1) return null;
            }

            await Task.Delay(250, cancellationToken);
        }

        return null;
    }

    private static IReadOnlyList<double?>? ParseElevations(string json, int expectedCount)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("elevation", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        if (array.GetArrayLength() != expectedCount)
        {
            return null;
        }

        var result = new List<double?>(expectedCount);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var value))
            {
                result.Add(value);
            }
            else
            {
                result.Add(null);
            }
        }

        return result;
    }

    private static string BuildCacheKey(IReadOnlyList<ElevationSamplePoint> points)
    {
        var coords = string.Join("|", points.Select(p => $"{p.Latitude:F4},{p.Longitude:F4}"));
        return $"ri:elev:{coords}";
    }
}
