using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.RouteIntelligence;

namespace RidePlanner.Infrastructure.RouteIntelligence;

public sealed class OpenMeteoWeatherService : IWeatherService
{
    private const string ForecastDailyFields =
        "weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum,wind_speed_10m_max,sunrise,sunset";

    private const string ArchiveDailyFields =
        "weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum,wind_speed_10m_max,sunrise,sunset";

    private const int ArchiveLagDays = 5;

    private readonly HttpClient _httpClient;
    private readonly WeatherSettings _settings;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OpenMeteoWeatherService> _logger;

    public OpenMeteoWeatherService(
        HttpClient httpClient,
        IOptions<RouteIntelligenceSettings> settings,
        IMemoryCache cache,
        ILogger<OpenMeteoWeatherService> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient;
        _settings = settings.Value.Weather;
        _cache = cache;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<WeatherMatrixResult> GetTripWeatherAsync(
        IReadOnlyList<WeatherStopRequest> stops,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled)
        {
            return new WeatherMatrixResult(false, [], ["Weather intelligence is disabled."]);
        }

        if (stops.Count == 0)
        {
            return new WeatherMatrixResult(false, [], ["No stops with coordinates were provided."]);
        }

        var today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var maxForecastDate = today.AddDays(Math.Max(1, _settings.MaxForecastDaysAhead));
        var archiveLatestSafeDate = today.AddDays(-ArchiveLagDays);

        var results = new WeatherStopDayResult[stops.Count];
        var warnings = new List<string>();
        var uncachedBuckets = new Dictionary<(WeatherDataSource Source, DateOnly QueryDate), List<(int Index, WeatherStopRequest Stop)>>();

        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            var (source, queryDate) = ResolveSourceAndQueryDate(stop.ArrivalDate, today, maxForecastDate, archiveLatestSafeDate);
            var cacheKey = BuildCacheKey(source, stop.Latitude, stop.Longitude, queryDate);

            if (_cache.TryGetValue(cacheKey, out CachedWeatherDay? cached) && cached is not null)
            {
                results[i] = ToStopDayResult(stop.StopId, stop.ArrivalDate, source, cached);
                continue;
            }

            var bucketKey = (source, queryDate);
            if (!uncachedBuckets.TryGetValue(bucketKey, out var bucket))
            {
                bucket = [];
                uncachedBuckets[bucketKey] = bucket;
            }

            bucket.Add((i, stop));
        }

        foreach (var ((source, queryDate), bucket) in uncachedBuckets)
        {
            var fetched = await FetchBucketAsync(source, queryDate, bucket, cancellationToken);
            if (!fetched.Success)
            {
                warnings.Add(
                    source == WeatherDataSource.Forecast
                        ? $"Live forecast unavailable for {queryDate:yyyy-MM-dd}."
                        : $"Historical weather unavailable for {queryDate:yyyy-MM-dd}.");

                foreach (var (index, stop) in bucket)
                {
                    results[index] = new WeatherStopDayResult(
                        stop.StopId,
                        stop.ArrivalDate,
                        WeatherDataSource.Unavailable,
                        null, null, null, null, null, null, null, null,
                        "Weather data temporarily unavailable.");
                }

                continue;
            }

            var cacheMinutes = source == WeatherDataSource.Forecast
                ? Math.Max(1, _settings.ForecastCacheMinutes)
                : Math.Max(1, _settings.ArchiveCacheMinutes);

            for (var b = 0; b < bucket.Count; b++)
            {
                var (index, stop) = bucket[b];
                var day = fetched.Items[b];

                if (day is null)
                {
                    results[index] = new WeatherStopDayResult(
                        stop.StopId,
                        stop.ArrivalDate,
                        WeatherDataSource.Unavailable,
                        null, null, null, null, null, null, null, null,
                        "No weather record returned for this location.");
                    continue;
                }

                var cacheKey = BuildCacheKey(source, stop.Latitude, stop.Longitude, queryDate);
                _cache.Set(cacheKey, day, TimeSpan.FromMinutes(cacheMinutes));
                results[index] = ToStopDayResult(stop.StopId, stop.ArrivalDate, source, day);
            }
        }

        var anyAvailable = results.Any(r => r.Source != WeatherDataSource.Unavailable);
        return new WeatherMatrixResult(anyAvailable, results, warnings);
    }

    private static (WeatherDataSource Source, DateOnly QueryDate) ResolveSourceAndQueryDate(
        DateOnly targetDate,
        DateOnly today,
        DateOnly maxForecastDate,
        DateOnly archiveLatestSafeDate)
    {
        if (targetDate >= archiveLatestSafeDate && targetDate <= maxForecastDate)
        {
            return (WeatherDataSource.Forecast, targetDate);
        }

        if (targetDate < archiveLatestSafeDate)
        {
            return (WeatherDataSource.Historical, targetDate);
        }

        // Future trip beyond forecast horizon: map onto the most recent completed same-calendar date.
        var shifted = ShiftYearSafe(targetDate, -1);
        while (shifted > archiveLatestSafeDate)
        {
            shifted = ShiftYearSafe(shifted, -1);
        }

        return (WeatherDataSource.TypicalConditions, shifted);
    }

    private static DateOnly ShiftYearSafe(DateOnly date, int yearsDelta)
    {
        var targetYear = date.Year + yearsDelta;
        var day = Math.Min(date.Day, DateTime.DaysInMonth(targetYear, date.Month));
        return new DateOnly(targetYear, date.Month, day);
    }

    private async Task<(bool Success, List<CachedWeatherDay?> Items)> FetchBucketAsync(
        WeatherDataSource source,
        DateOnly queryDate,
        List<(int Index, WeatherStopRequest Stop)> bucket,
        CancellationToken cancellationToken)
    {
        var isForecast = source == WeatherDataSource.Forecast;
        var baseUrl = (isForecast ? _settings.ForecastBaseUrl : _settings.ArchiveBaseUrl).TrimEnd('/');
        var path = isForecast ? "/forecast" : "/archive";
        var dailyFields = isForecast ? ForecastDailyFields : ArchiveDailyFields;

        var latitudes = string.Join(",", bucket.Select(b => b.Stop.Latitude.ToString("F4", CultureInfo.InvariantCulture)));
        var longitudes = string.Join(",", bucket.Select(b => b.Stop.Longitude.ToString("F4", CultureInfo.InvariantCulture)));
        var dateText = queryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var url = $"{baseUrl}{path}?latitude={latitudes}&longitude={longitudes}" +
                  $"&start_date={dateText}&end_date={dateText}" +
                  $"&daily={dailyFields}&timezone=auto";

        var json = await SendWithSingleRetryAsync(url, cancellationToken);
        if (json is null)
        {
            return (false, []);
        }

        try
        {
            var parsed = ParseWeatherResponse(json, bucket.Count);
            return parsed is not null ? (true, parsed) : (false, []);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse Open-Meteo {Source} response for {Date}.", source, dateText);
            return (false, []);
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
                    "Open-Meteo weather returned HTTP {StatusCode} (attempt {Attempt}).",
                    (int)response.StatusCode,
                    attempt + 1);

                if (!isTransient || attempt == 1)
                {
                    return null;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Open-Meteo weather timed out after {TimeoutSeconds}s (attempt {Attempt}).", timeoutSeconds, attempt + 1);
                if (attempt == 1) return null;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Open-Meteo weather transport failure (attempt {Attempt}).", attempt + 1);
                if (attempt == 1) return null;
            }

            await Task.Delay(250, cancellationToken);
        }

        return null;
    }

    private static List<CachedWeatherDay?>? ParseWeatherResponse(string json, int expectedCount)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (expectedCount != 1) return null;
            return [ParseLocationDailyObject(root)];
        }

        if (root.ValueKind == JsonValueKind.Array)
        {
            if (root.GetArrayLength() != expectedCount) return null;

            var list = new List<CachedWeatherDay?>(expectedCount);
            foreach (var element in root.EnumerateArray())
            {
                list.Add(ParseLocationDailyObject(element));
            }

            return list;
        }

        return null;
    }

    private static CachedWeatherDay? ParseLocationDailyObject(JsonElement element)
    {
        if (!element.TryGetProperty("daily", out var daily) || daily.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new CachedWeatherDay(
            TempMinC: GetFirstNullableDouble(daily, "temperature_2m_min"),
            TempMaxC: GetFirstNullableDouble(daily, "temperature_2m_max"),
            PrecipitationProbabilityPct: GetFirstNullableInt(daily, "precipitation_probability_max"),
            PrecipitationMm: GetFirstNullableDouble(daily, "precipitation_sum"),
            MaxWindSpeedKmh: GetFirstNullableDouble(daily, "wind_speed_10m_max"),
            WeatherCode: GetFirstNullableInt(daily, "weather_code"),
            SunriseIso: GetFirstNullableString(daily, "sunrise"),
            SunsetIso: GetFirstNullableString(daily, "sunset"));
    }

    private static double? GetFirstNullableDouble(JsonElement daily, string propertyName)
    {
        if (!daily.TryGetProperty(propertyName, out var arr) ||
            arr.ValueKind != JsonValueKind.Array ||
            arr.GetArrayLength() == 0)
        {
            return null;
        }

        var item = arr[0];
        return item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var value)
            ? Math.Round(value, 1, MidpointRounding.AwayFromZero)
            : null;
    }

    private static int? GetFirstNullableInt(JsonElement daily, string propertyName)
    {
        if (!daily.TryGetProperty(propertyName, out var arr) ||
            arr.ValueKind != JsonValueKind.Array ||
            arr.GetArrayLength() == 0)
        {
            return null;
        }

        var item = arr[0];
        if (item.ValueKind != JsonValueKind.Number) return null;
        if (item.TryGetInt32(out var intVal)) return intVal;
        if (item.TryGetDouble(out var dblVal)) return (int)Math.Round(dblVal, MidpointRounding.AwayFromZero);
        return null;
    }

    private static string? GetFirstNullableString(JsonElement daily, string propertyName)
    {
        if (!daily.TryGetProperty(propertyName, out var arr) ||
            arr.ValueKind != JsonValueKind.Array ||
            arr.GetArrayLength() == 0)
        {
            return null;
        }

        var item = arr[0];
        return item.ValueKind == JsonValueKind.String ? item.GetString() : null;
    }

    private static WeatherStopDayResult ToStopDayResult(
        Guid stopId,
        DateOnly displayDate,
        WeatherDataSource source,
        CachedWeatherDay cached) =>
        new(
            stopId,
            displayDate,
            source,
            cached.TempMinC,
            cached.TempMaxC,
            cached.PrecipitationProbabilityPct,
            cached.PrecipitationMm,
            cached.MaxWindSpeedKmh,
            cached.WeatherCode,
            cached.SunriseIso,
            cached.SunsetIso);

    private static string BuildCacheKey(WeatherDataSource source, double lat, double lon, DateOnly date) =>
        $"ri:wx:{source}:{lat:F3},{lon:F3}:{date:yyyy-MM-dd}";

    private sealed record CachedWeatherDay(
        double? TempMinC,
        double? TempMaxC,
        int? PrecipitationProbabilityPct,
        double? PrecipitationMm,
        double? MaxWindSpeedKmh,
        int? WeatherCode,
        string? SunriseIso,
        string? SunsetIso);
}
