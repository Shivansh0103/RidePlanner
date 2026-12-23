using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.Copilot;

namespace RidePlanner.Infrastructure.Copilot;

public sealed class GoogleRoutesDistanceService : IRouteDistanceService
{
    private const string RoutesFieldMask = "routes.distanceMeters";

    private readonly HttpClient _httpClient;
    private readonly GoogleMapsServerSettings _settings;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GoogleRoutesDistanceService> _logger;

    public GoogleRoutesDistanceService(
        HttpClient httpClient,
        IOptions<GoogleMapsServerSettings> settings,
        IMemoryCache cache,
        ILogger<GoogleRoutesDistanceService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _cache = cache;
        _logger = logger;
    }

    public async Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
        IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
        CancellationToken cancellationToken = default)
    {
        if (orderedWaypoints.Count < 2)
        {
            return new RouteDistanceResult(
                false,
                null,
                "At least two verified stops are required to compute authoritative route distance.");
        }

        if (!_settings.IsConfigured)
        {
            return new RouteDistanceResult(
                false,
                null,
                "Server-side Google Routes key is not configured; fuel remains pending until route distance is calculated.");
        }

        var cacheKey = BuildCacheKey(orderedWaypoints);
        if (_cache.TryGetValue(cacheKey, out RouteDistanceResult? cached) && cached is not null)
        {
            return cached;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.PerRequestTimeoutSeconds)));

        try
        {
            var endpoint = $"{_settings.RoutesBaseUrl.TrimEnd('/')}/directions/v2:computeRoutes";
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("X-Goog-Api-Key", _settings.ApiKey.Trim());
            request.Headers.Add("X-Goog-FieldMask", RoutesFieldMask);

            var origin = ToWaypointPayload(orderedWaypoints[0]);
            var destination = ToWaypointPayload(orderedWaypoints[^1]);
            var intermediates = orderedWaypoints
                .Skip(1)
                .Take(orderedWaypoints.Count - 2)
                .Select(ToWaypointPayload)
                .ToArray();

            object payload = intermediates.Length > 0
                ? new
                {
                    origin,
                    destination,
                    intermediates,
                    travelMode = "DRIVE"
                }
                : new
                {
                    origin,
                    destination,
                    travelMode = "DRIVE"
                };

            request.Content = JsonContent.Create(payload);

            using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Google Routes computeRoutes failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);

                return new RouteDistanceResult(
                    false,
                    null,
                    "Authoritative route distance is temporarily unavailable; fuel remains pending.");
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var distanceKm = ParseDistanceKm(json);

            if (!distanceKm.HasValue || distanceKm.Value <= 0)
            {
                return new RouteDistanceResult(
                    false,
                    null,
                    "No drivable route was found between the verified stops; fuel remains pending.");
            }

            var result = new RouteDistanceResult(true, distanceKm.Value, null);
            _cache.Set(
                cacheKey,
                result,
                TimeSpan.FromMinutes(Math.Max(1, _settings.CacheTtlMinutes)));

            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Google Routes computeRoutes timed out after {TimeoutSeconds}s.", _settings.PerRequestTimeoutSeconds);
            return new RouteDistanceResult(
                false,
                null,
                "Authoritative route distance calculation timed out; fuel remains pending.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Google Routes computeRoutes failed due to transport or payload error.");
            return new RouteDistanceResult(
                false,
                null,
                "Authoritative route distance is temporarily unavailable; fuel remains pending.");
        }
    }

    private static object ToWaypointPayload(VerifiedWaypoint waypoint) =>
        !string.IsNullOrWhiteSpace(waypoint.PlaceId)
            ? new { placeId = waypoint.PlaceId }
            : new
            {
                location = new
                {
                    latLng = new
                    {
                        latitude = waypoint.Latitude,
                        longitude = waypoint.Longitude
                    }
                }
            };

    private static decimal? ParseDistanceKm(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("routes", out var routesArray) ||
            routesArray.ValueKind != JsonValueKind.Array ||
            routesArray.GetArrayLength() == 0)
        {
            return null;
        }

        var firstRoute = routesArray[0];
        if (!firstRoute.TryGetProperty("distanceMeters", out var metersProp) ||
            !metersProp.TryGetDouble(out var meters) ||
            meters <= 0)
        {
            return null;
        }

        return Math.Round((decimal)meters / 1000m, 2, MidpointRounding.AwayFromZero);
    }

    private static string BuildCacheKey(IReadOnlyList<VerifiedWaypoint> waypoints)
    {
        var segments = waypoints.Select(w =>
            !string.IsNullOrWhiteSpace(w.PlaceId)
                ? w.PlaceId
                : $"{w.Latitude:F5},{w.Longitude:F5}");
        return $"copilot:route:{string.Join("|", segments)}";
    }
}
