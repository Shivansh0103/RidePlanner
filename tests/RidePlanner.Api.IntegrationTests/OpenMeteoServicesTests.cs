using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Infrastructure.RouteIntelligence;

namespace RidePlanner.Api.IntegrationTests;

public class OpenMeteoServicesTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
        public List<Uri> RequestUris { get; } = [];

        public void Enqueue(HttpStatusCode statusCode, string body) => _responses.Enqueue((statusCode, body));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!);
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No queued HTTP response.");
            }

            var (status, body) = _responses.Dequeue();
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static RouteIntelligenceSettings CreateSettings() => new()
    {
        Weather = new WeatherSettings
        {
            Enabled = true,
            ForecastBaseUrl = "https://api.open-meteo.com/v1",
            ArchiveBaseUrl = "https://archive-api.open-meteo.com/v1",
            TimeoutSeconds = 5,
            ForecastCacheMinutes = 60,
            ArchiveCacheMinutes = 1440,
            MaxForecastDaysAhead = 15
        },
        Elevation = new ElevationSettings
        {
            Enabled = true,
            BaseUrl = "https://api.open-meteo.com/v1",
            TimeoutSeconds = 5,
            MaxSamplePoints = 100,
            CacheMinutes = 1440
        }
    };

    [Fact]
    public async Task WeatherService_RoutesForecastAndTypicalArchiveAndCachesResults()
    {
        var handler = new StubHttpMessageHandler();
        // Bucket 1: Forecast (2026-12-30, single object)
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "daily": {
                "temperature_2m_min": [2.1],
                "temperature_2m_max": [14.6],
                "precipitation_probability_max": [25],
                "precipitation_sum": [0.0],
                "wind_speed_10m_max": [18.4],
                "weather_code": [1],
                "sunrise": ["2026-12-30T07:12"],
                "sunset": ["2026-12-30T17:34"]
              }
            }
            """);
        // Bucket 2: TypicalConditions archive (2027-06-15 -> 2026-06-15, array for 2 stops)
        handler.Enqueue(HttpStatusCode.OK, """
            [
              {
                "daily": {
                  "temperature_2m_min": [4.0],
                  "temperature_2m_max": [19.2],
                  "precipitation_sum": [1.5],
                  "wind_speed_10m_max": [22.0],
                  "weather_code": [2],
                  "sunrise": ["2026-06-15T05:18"],
                  "sunset": ["2026-06-15T19:40"]
                }
              },
              {
                "daily": {
                  "temperature_2m_min": [-2.0],
                  "temperature_2m_max": [10.0],
                  "precipitation_sum": [0.0],
                  "wind_speed_10m_max": [44.0],
                  "weather_code": [3],
                  "sunrise": ["2026-06-15T05:16"],
                  "sunset": ["2026-06-15T19:42"]
                }
              }
            ]
            """);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 12, 29, 6, 0, 0, TimeSpan.Zero));
        var service = new OpenMeteoWeatherService(
            new HttpClient(handler),
            Options.Create(CreateSettings()),
            cache,
            NullLogger<OpenMeteoWeatherService>.Instance,
            timeProvider);

        var stops = new List<WeatherStopRequest>
        {
            new(Guid.NewGuid(), "Delhi", 28.6139, 77.2090, new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 30)),
            new(Guid.NewGuid(), "Manali", 32.2432, 77.1892, new DateOnly(2027, 6, 15), new DateOnly(2027, 6, 15)),
            new(Guid.NewGuid(), "Sarchu", 32.9050, 77.5800, new DateOnly(2027, 6, 15), new DateOnly(2027, 6, 15))
        };

        var result = await service.GetTripWeatherAsync(stops);

        Assert.True(result.IsAvailable);
        Assert.Equal(3, result.Days.Count);
        Assert.Equal(2, handler.RequestUris.Count);
        Assert.Contains("/forecast", handler.RequestUris[0].ToString());
        Assert.Contains("/archive", handler.RequestUris[1].ToString());
        Assert.Contains("start_date=2026-06-15", handler.RequestUris[1].ToString());
        Assert.DoesNotContain("precipitation_probability_max", handler.RequestUris[1].ToString());

        Assert.Equal(WeatherDataSource.Forecast, result.Days[0].Source);
        Assert.Equal(25, result.Days[0].PrecipitationProbabilityPct);
        Assert.Equal(WeatherDataSource.TypicalConditions, result.Days[1].Source);
        Assert.Equal(WeatherDataSource.TypicalConditions, result.Days[2].Source);
        Assert.Equal(-2.0, result.Days[2].TempMinC);

        // Second call should hit IMemoryCache with zero additional HTTP calls.
        var cachedResult = await service.GetTripWeatherAsync(stops);
        Assert.True(cachedResult.IsAvailable);
        Assert.Equal(2, handler.RequestUris.Count);
    }

    [Fact]
    public async Task WeatherService_RetriesOnceOnTransient503AndHandlesLeapDay()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, "{}");
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "daily": {
                "temperature_2m_min": [5.0],
                "temperature_2m_max": [15.0],
                "precipitation_sum": [0.0],
                "wind_speed_10m_max": [10.0],
                "weather_code": [0],
                "sunrise": ["2027-02-28T06:50"],
                "sunset": ["2027-02-28T18:15"]
              }
            }
            """);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 12, 29, 6, 0, 0, TimeSpan.Zero));
        var service = new OpenMeteoWeatherService(
            new HttpClient(handler),
            Options.Create(CreateSettings()),
            cache,
            NullLogger<OpenMeteoWeatherService>.Instance,
            timeProvider);

        // Leap day far in the future -> shifted safely to 2026-02-28 in archive
        var stops = new List<WeatherStopRequest>
        {
            new(Guid.NewGuid(), "Jaipur", 26.9124, 75.7873, new DateOnly(2028, 2, 29), new DateOnly(2028, 2, 29))
        };

        var result = await service.GetTripWeatherAsync(stops);

        Assert.True(result.IsAvailable);
        Assert.Equal(2, handler.RequestUris.Count);
        Assert.Contains("start_date=2026-02-28", handler.RequestUris[1].ToString());
        Assert.Equal(WeatherDataSource.TypicalConditions, result.Days[0].Source);
    }

    [Fact]
    public async Task ElevationService_BatchesPointsCachesAndDegradesGracefully()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, """{ "elevation": [2050.0, 3978.5] }""");

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new OpenMeteoElevationService(
            new HttpClient(handler),
            Options.Create(CreateSettings()),
            cache,
            NullLogger<OpenMeteoElevationService>.Instance);

        var points = new List<ElevationSamplePoint>
        {
            new(32.2432, 77.1892, 0),
            new(32.3716, 77.2466, 20)
        };

        var result = await service.GetElevationsMetersAsync(points);
        Assert.True(result.IsAvailable);
        Assert.Equal([2050.0, 3978.5], result.ElevationsMeters);
        Assert.Single(handler.RequestUris);

        // Cached hit
        var cached = await service.GetElevationsMetersAsync(points);
        Assert.True(cached.IsAvailable);
        Assert.Single(handler.RequestUris);
    }

    [Fact]
    public async Task ElevationService_WhenDisabled_SkipsHttpAndReturnsUnavailable()
    {
        var handler = new StubHttpMessageHandler();
        var settings = CreateSettings();
        settings.Elevation.Enabled = false;

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new OpenMeteoElevationService(
            new HttpClient(handler),
            Options.Create(settings),
            cache,
            NullLogger<OpenMeteoElevationService>.Instance);

        var result = await service.GetElevationsMetersAsync([new ElevationSamplePoint(32.24, 77.18)]);

        Assert.False(result.IsAvailable);
        Assert.Empty(handler.RequestUris);
    }
}
