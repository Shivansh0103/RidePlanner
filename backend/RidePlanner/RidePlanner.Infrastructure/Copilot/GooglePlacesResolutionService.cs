using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.Copilot;

namespace RidePlanner.Infrastructure.Copilot;

public sealed class GooglePlacesResolutionService : IPlaceResolutionService
{
    private const string SearchFieldMask = "places.id,places.displayName,places.formattedAddress,places.location";
    private const string DetailsFieldMask = "id,displayName,formattedAddress,location";

    private readonly HttpClient _httpClient;
    private readonly GoogleMapsServerSettings _settings;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GooglePlacesResolutionService> _logger;

    public GooglePlacesResolutionService(
        HttpClient httpClient,
        IOptions<GoogleMapsServerSettings> settings,
        IMemoryCache cache,
        ILogger<GooglePlacesResolutionService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _cache = cache;
        _logger = logger;
    }

    public async Task<PlaceResolutionOutcome> ResolvePlaceAsync(
        string searchQuery,
        string? approximateLocation,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchQuery))
        {
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                "Stop search query is empty.");
        }

        if (!_settings.IsConfigured)
        {
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                "Server-side Google Places key is not configured. Please select this stop manually.");
        }

        var fullQuery = BuildCombinedQuery(searchQuery, approximateLocation);
        var cacheKey = $"copilot:places:search:{fullQuery.ToUpperInvariant()}";

        if (_cache.TryGetValue(cacheKey, out PlaceResolutionOutcome? cached) && cached is not null)
        {
            return cached;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.PerRequestTimeoutSeconds)));

        try
        {
            var endpoint = $"{_settings.PlacesBaseUrl.TrimEnd('/')}/v1/places:searchText";
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Add("X-Goog-Api-Key", _settings.ApiKey.Trim());
            request.Headers.Add("X-Goog-FieldMask", SearchFieldMask);
            request.Content = JsonContent.Create(new
            {
                textQuery = fullQuery,
                pageSize = Math.Clamp(_settings.MaxCandidates, 1, 5)
            });

            using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Google Places search failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);

                return new PlaceResolutionOutcome(
                    PlaceResolutionStatus.Unresolved,
                    null,
                    [],
                    "Unable to verify location with Google Places right now. Please select it manually.");
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var candidates = ParseSearchResults(json, Math.Clamp(_settings.MaxCandidates, 1, 5));
            var outcome = ClassifyCandidates(searchQuery, candidates);

            _cache.Set(
                cacheKey,
                outcome,
                TimeSpan.FromMinutes(Math.Max(1, _settings.CacheTtlMinutes)));

            return outcome;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Google Places search timed out after {TimeoutSeconds}s.", _settings.PerRequestTimeoutSeconds);
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                "Google Places lookup timed out. Please confirm this stop manually.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Google Places search failed due to transport or payload error.");
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                "Unable to verify location with Google Places right now. Please select it manually.");
        }
    }

    public async Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(
        string placeId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(placeId) || !_settings.IsConfigured)
        {
            return null;
        }

        var trimmedId = placeId.Trim();
        var cacheKey = $"copilot:places:details:{trimmedId}";

        if (_cache.TryGetValue(cacheKey, out VerifiedPlaceResult? cached) && cached is not null)
        {
            return cached;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.PerRequestTimeoutSeconds)));

        try
        {
            var endpoint = $"{_settings.PlacesBaseUrl.TrimEnd('/')}/v1/places/{Uri.EscapeDataString(trimmedId)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.Add("X-Goog-Api-Key", _settings.ApiKey.Trim());
            request.Headers.Add("X-Goog-FieldMask", DetailsFieldMask);

            using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Google Places verification by ID failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var doc = JsonDocument.Parse(json);
            var verified = TryParsePlaceElement(doc.RootElement);

            if (verified is not null)
            {
                _cache.Set(
                    cacheKey,
                    verified,
                    TimeSpan.FromMinutes(Math.Max(1, _settings.CacheTtlMinutes)));
            }

            return verified;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Google Places verification timed out after {TimeoutSeconds}s.", _settings.PerRequestTimeoutSeconds);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Google Places verification failed due to transport or payload error.");
            return null;
        }
    }

    private static string BuildCombinedQuery(string searchQuery, string? approximateLocation)
    {
        var query = searchQuery.Trim();
        if (string.IsNullOrWhiteSpace(approximateLocation))
        {
            return query;
        }

        var approx = approximateLocation.Trim();
        var primaryApproxToken = approx.Split(',')[0].Trim();
        if (!string.IsNullOrEmpty(primaryApproxToken) &&
            query.Contains(primaryApproxToken, StringComparison.OrdinalIgnoreCase))
        {
            return query;
        }

        return $"{query}, {approx}";
    }

    private static List<VerifiedPlaceResult> ParseSearchResults(string json, int maxCandidates)
    {
        var results = new List<VerifiedPlaceResult>();
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("places", out var placesArray) ||
            placesArray.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var element in placesArray.EnumerateArray())
        {
            var parsed = TryParsePlaceElement(element);
            if (parsed is not null)
            {
                results.Add(parsed);
                if (results.Count >= maxCandidates)
                {
                    break;
                }
            }
        }

        return results;
    }

    private static VerifiedPlaceResult? TryParsePlaceElement(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var placeId = element.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String
            ? idProp.GetString()
            : null;

        var formattedAddress = element.TryGetProperty("formattedAddress", out var addrProp) && addrProp.ValueKind == JsonValueKind.String
            ? addrProp.GetString()
            : null;

        string? displayName = null;
        if (element.TryGetProperty("displayName", out var displayProp))
        {
            if (displayProp.ValueKind == JsonValueKind.Object &&
                displayProp.TryGetProperty("text", out var textProp) &&
                textProp.ValueKind == JsonValueKind.String)
            {
                displayName = textProp.GetString();
            }
            else if (displayProp.ValueKind == JsonValueKind.String)
            {
                displayName = displayProp.GetString();
            }
        }

        if (!element.TryGetProperty("location", out var locationProp) ||
            locationProp.ValueKind != JsonValueKind.Object ||
            !locationProp.TryGetProperty("latitude", out var latProp) ||
            !locationProp.TryGetProperty("longitude", out var lngProp) ||
            !latProp.TryGetDouble(out var latitude) ||
            !lngProp.TryGetDouble(out var longitude))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(placeId) ||
            string.IsNullOrWhiteSpace(formattedAddress) ||
            latitude < -90 || latitude > 90 ||
            longitude < -180 || longitude > 180)
        {
            return null;
        }

        return new VerifiedPlaceResult(
            placeId.Trim(),
            string.IsNullOrWhiteSpace(displayName) ? formattedAddress.Trim() : displayName.Trim(),
            formattedAddress.Trim(),
            latitude,
            longitude);
    }

    private static PlaceResolutionOutcome ClassifyCandidates(
        string searchQuery,
        IReadOnlyList<VerifiedPlaceResult> candidates)
    {
        if (candidates.Count == 0)
        {
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                $"No authoritative Google Place match found for '{searchQuery}'.");
        }

        if (candidates.Count == 1)
        {
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Resolved,
                candidates[0],
                [],
                null);
        }

        var leadingTerm = searchQuery.Split(',')[0].Trim();
        var exactMatches = candidates
            .Where(c => string.Equals(c.DisplayName.Trim(), leadingTerm, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (exactMatches.Count == 1)
        {
            return new PlaceResolutionOutcome(
                PlaceResolutionStatus.Resolved,
                exactMatches[0],
                [],
                null);
        }

        return new PlaceResolutionOutcome(
            PlaceResolutionStatus.Ambiguous,
            null,
            candidates,
            $"Multiple Google Place matches found for '{searchQuery}'. Please confirm the exact location.");
    }
}
