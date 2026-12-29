using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Infrastructure.Copilot;

namespace RidePlanner.Infrastructure.RouteIntelligence;

public sealed class GooglePlacePhotoService : IPlacePhotoService
{
    private const string PhotosFieldMask = "photos";
    private const int MaxPhotoBytes = 5 * 1024 * 1024; // 5 MB safety guard per image

    private readonly HttpClient _httpClient;
    private readonly GoogleMapsServerSettings _mapsSettings;
    private readonly PlacePhotosSettings _photoSettings;
    private readonly PlacePhotoCache _cache;
    private readonly ILogger<GooglePlacePhotoService> _logger;

    public GooglePlacePhotoService(
        HttpClient httpClient,
        IOptions<GoogleMapsServerSettings> mapsSettings,
        IOptions<RouteIntelligenceSettings> routeIntelligenceSettings,
        PlacePhotoCache cache,
        ILogger<GooglePlacePhotoService> logger)
    {
        _httpClient = httpClient;
        _mapsSettings = mapsSettings.Value;
        _photoSettings = routeIntelligenceSettings.Value.PlacePhotos;
        _cache = cache;
        _logger = logger;
    }

    public async Task<PlacePhotoMetadata?> GetPrimaryPhotoMetadataAsync(
        string placeId,
        CancellationToken cancellationToken = default)
    {
        var list = await GetPhotosMetadataAsync(placeId, 6, cancellationToken);
        return list.Count > 0 ? list[0] : null;
    }

    public async Task<IReadOnlyList<PlacePhotoMetadata>> GetPhotosMetadataAsync(
        string placeId,
        int maxPhotos = 6,
        CancellationToken cancellationToken = default)
    {
        if (!_photoSettings.Enabled || !_mapsSettings.IsConfigured || string.IsNullOrWhiteSpace(placeId))
        {
            return [];
        }

        var safeMax = Math.Clamp(maxPhotos, 1, 6);
        var cacheKey = $"ri:photo:meta-list:{placeId}";
        if (_cache.TryGet(cacheKey, out CachedMetadataList? cached) && cached is not null)
        {
            return cached.Photos.Take(safeMax).ToList();
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _mapsSettings.PerRequestTimeoutSeconds)));

        try
        {
            var baseUrl = _mapsSettings.PlacesBaseUrl.TrimEnd('/');
            var url = $"{baseUrl}/v1/places/{Uri.EscapeDataString(placeId)}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Goog-Api-Key", _mapsSettings.ApiKey.Trim());
            request.Headers.Add("X-Goog-FieldMask", PhotosFieldMask);

            using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Google Place Details (photos) failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);
                return [];
            }

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var photos = ParsePhotosList(json, 6);

            var ttl = TimeSpan.FromMinutes(Math.Max(1, _photoSettings.CacheMinutes));
            // Cache misses briefly (30m) as well to avoid repeatedly probing places with zero photos.
            _cache.Set(
                cacheKey,
                new CachedMetadataList(photos),
                Math.Max(512, photos.Count * 512),
                photos.Count == 0 ? TimeSpan.FromMinutes(30) : ttl);

            return photos.Take(safeMax).ToList();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Google Place Details (photos) timed out.");
            return [];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "Google Place Details (photos) failed due to transport or payload error.");
            return [];
        }
    }

    public async Task<PlacePhotoContent?> GetPhotoMediaAsync(
        PlacePhotoMetadata metadata,
        int maxWidthPx,
        CancellationToken cancellationToken = default)
    {
        if (!_photoSettings.Enabled || !_mapsSettings.IsConfigured || string.IsNullOrWhiteSpace(metadata.PhotoName))
        {
            return null;
        }

        var cacheKey = $"ri:photo:media:{metadata.PhotoName}:w{maxWidthPx}";
        if (_cache.TryGet(cacheKey, out PlacePhotoContent? cached) && cached is not null)
        {
            return cached;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(3, _mapsSettings.PerRequestTimeoutSeconds)));

        try
        {
            var baseUrl = _mapsSettings.PlacesBaseUrl.TrimEnd('/');
            var url = $"{baseUrl}/v1/{metadata.PhotoName.TrimStart('/')}/media?maxWidthPx={maxWidthPx}";

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Goog-Api-Key", _mapsSettings.ApiKey.Trim());

            using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Google Place Photo media failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);
                return null;
            }

            if (response.Content.Headers.ContentLength is > MaxPhotoBytes)
            {
                _logger.LogWarning("Google Place Photo media exceeded max allowed size ({Bytes} bytes).", response.Content.Headers.ContentLength);
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeoutCts.Token);
            if (bytes.Length == 0 || bytes.Length > MaxPhotoBytes)
            {
                return null;
            }

            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(contentType) || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Google Place Photo media returned unexpected content type {ContentType}.", contentType);
                return null;
            }

            var content = new PlacePhotoContent(bytes, contentType, metadata.AttributionText, metadata.AttributionUri);
            var ttl = TimeSpan.FromMinutes(Math.Max(1, _photoSettings.CacheMinutes));
            _cache.Set(cacheKey, content, bytes.LongLength, ttl);

            return content;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Google Place Photo media timed out.");
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Google Place Photo media failed due to transport error.");
            return null;
        }
    }

    private static IReadOnlyList<PlacePhotoMetadata> ParsePhotosList(string json, int maxPhotos)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("photos", out var photosArray) ||
            photosArray.ValueKind != JsonValueKind.Array ||
            photosArray.GetArrayLength() == 0)
        {
            return [];
        }

        var landscape = new List<PlacePhotoMetadata>();
        var portrait = new List<PlacePhotoMetadata>();

        foreach (var photo in photosArray.EnumerateArray())
        {
            if (!photo.TryGetProperty("name", out var nameProp) || nameProp.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var name = nameProp.GetString();
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            int? width = photo.TryGetProperty("widthPx", out var wProp) && wProp.TryGetInt32(out var w) ? w : null;
            int? height = photo.TryGetProperty("heightPx", out var hProp) && hProp.TryGetInt32(out var h) ? h : null;

            string? attrText = null;
            string? attrUri = null;
            if (photo.TryGetProperty("authorAttributions", out var attrs) &&
                attrs.ValueKind == JsonValueKind.Array &&
                attrs.GetArrayLength() > 0)
            {
                var firstAttr = attrs[0];
                if (firstAttr.TryGetProperty("displayName", out var dn) && dn.ValueKind == JsonValueKind.String)
                {
                    attrText = dn.GetString();
                }

                if (firstAttr.TryGetProperty("uri", out var u) && u.ValueKind == JsonValueKind.String)
                {
                    attrUri = u.GetString();
                }
            }

            var candidate = new PlacePhotoMetadata(name, attrText, attrUri, width, height);
            if (width.HasValue && height.HasValue && width.Value >= height.Value)
            {
                landscape.Add(candidate);
            }
            else
            {
                portrait.Add(candidate);
            }
        }

        // Order landscape shots first for crisp banners/galleries, capped to protect monthly quota.
        return landscape.Concat(portrait).Take(maxPhotos).ToList();
    }

    private sealed record CachedMetadataList(IReadOnlyList<PlacePhotoMetadata> Photos);
}
