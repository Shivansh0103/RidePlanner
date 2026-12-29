using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RidePlanner.Infrastructure.Copilot;
using RidePlanner.Infrastructure.RouteIntelligence;

namespace RidePlanner.Api.IntegrationTests;

public class GooglePlacePhotoServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();
        public List<HttpRequestMessage> Requests { get; } = [];

        public void EnqueueJson(HttpStatusCode status, string json) =>
            _responses.Enqueue(() => new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });

        public void EnqueueBytes(HttpStatusCode status, byte[] bytes, string mediaType) =>
            _responses.Enqueue(() =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
                content.Headers.ContentLength = bytes.LongLength;
                return new HttpResponseMessage(status) { Content = content };
            });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No queued HTTP response.");
            }

            return Task.FromResult(_responses.Dequeue()());
        }
    }

    private static GoogleMapsServerSettings MapsSettings(string key = "test-server-key") => new()
    {
        ApiKey = key,
        PlacesBaseUrl = "https://places.googleapis.com",
        PerRequestTimeoutSeconds = 5
    };

    private static RouteIntelligenceSettings RiSettings(bool enabled = true) => new()
    {
        PlacePhotos = new PlacePhotosSettings
        {
            Enabled = enabled,
            CacheMinutes = 360,
            DefaultMaxWidthPx = 640
        }
    };

    [Fact]
    public async Task GetPrimaryPhotoMetadataAsync_PrefersLandscapeUsesEssentialsFieldMaskAndCaches()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """
            {
              "photos": [
                {
                  "name": "places/ChIJ1/photos/portrait",
                  "widthPx": 800,
                  "heightPx": 1200,
                  "authorAttributions": [{ "displayName": "Portrait User", "uri": "https://example.com/p" }]
                },
                {
                  "name": "places/ChIJ1/photos/landscape",
                  "widthPx": 1600,
                  "heightPx": 900,
                  "authorAttributions": [{ "displayName": "आकाश Sharma", "uri": "https://example.com/l" }]
                }
              ]
            }
            """);

        using var cache = new PlacePhotoCache();
        var service = new GooglePlacePhotoService(
            new HttpClient(handler),
            Options.Create(MapsSettings()),
            Options.Create(RiSettings()),
            cache,
            NullLogger<GooglePlacePhotoService>.Instance);

        var meta = await service.GetPrimaryPhotoMetadataAsync("ChIJ1");

        Assert.NotNull(meta);
        Assert.Equal("places/ChIJ1/photos/landscape", meta.PhotoName);
        Assert.Equal("आकाश Sharma", meta.AttributionText);
        Assert.Single(handler.Requests);
        Assert.Equal("photos", handler.Requests[0].Headers.GetValues("X-Goog-FieldMask").Single());
        Assert.Equal("test-server-key", handler.Requests[0].Headers.GetValues("X-Goog-Api-Key").Single());
        Assert.DoesNotContain("key=", handler.Requests[0].RequestUri!.ToString());

        // Second lookup hits cache.
        var cached = await service.GetPrimaryPhotoMetadataAsync("ChIJ1");
        Assert.Equal(meta.PhotoName, cached?.PhotoName);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetPhotoMediaAsync_FetchesBytesUsesHeaderKeyAndCaches()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """
            {
              "photos": [
                {
                  "name": "places/ChIJ2/photos/hero",
                  "widthPx": 1200,
                  "heightPx": 800,
                  "authorAttributions": [{ "displayName": "Rider", "uri": "https://example.com" }]
                }
              ]
            }
            """);
        handler.EnqueueBytes(HttpStatusCode.OK, [0xFF, 0xD8, 0xFF, 0xE0], "image/jpeg");

        using var cache = new PlacePhotoCache();
        var service = new GooglePlacePhotoService(
            new HttpClient(handler),
            Options.Create(MapsSettings()),
            Options.Create(RiSettings()),
            cache,
            NullLogger<GooglePlacePhotoService>.Instance);

        var meta = await service.GetPrimaryPhotoMetadataAsync("ChIJ2");
        Assert.NotNull(meta);

        var media = await service.GetPhotoMediaAsync(meta, 640);
        Assert.NotNull(media);
        Assert.Equal("image/jpeg", media.ContentType);
        Assert.Equal(4, media.Bytes.Length);
        Assert.Contains("maxWidthPx=640", handler.Requests[1].RequestUri!.ToString());
        Assert.DoesNotContain("key=", handler.Requests[1].RequestUri!.ToString());

        // Cached media hit.
        var cached = await service.GetPhotoMediaAsync(meta, 640);
        Assert.NotNull(cached);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetPrimaryPhotoMetadataAsync_WhenDisabledOrMissingKey_ReturnsNullWithoutHttpCall()
    {
        var handler = new StubHttpMessageHandler();
        using var cache = new PlacePhotoCache();
        var service = new GooglePlacePhotoService(
            new HttpClient(handler),
            Options.Create(MapsSettings(key: "")),
            Options.Create(RiSettings(enabled: true)),
            cache,
            NullLogger<GooglePlacePhotoService>.Instance);

        var meta = await service.GetPrimaryPhotoMetadataAsync("ChIJ3");

        Assert.Null(meta);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetPhotoMediaAsync_WhenQuotaExceededOrNonImage_ReturnsNullGracefully()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.TooManyRequests, "{}");

        using var cache = new PlacePhotoCache();
        var service = new GooglePlacePhotoService(
            new HttpClient(handler),
            Options.Create(MapsSettings()),
            Options.Create(RiSettings()),
            cache,
            NullLogger<GooglePlacePhotoService>.Instance);

        var meta = new RidePlanner.Application.Abstractions.RouteIntelligence.PlacePhotoMetadata(
            "places/ChIJ4/photos/x", "A", null, 800, 600);

        var result = await service.GetPhotoMediaAsync(meta, 400);
        Assert.Null(result);
    }

    [Fact]
    public async Task GetPhotosMetadataAsync_OrdersLandscapeFirstCapsAtSixAndCaches()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """
            {
              "photos": [
                { "name": "places/p/photos/port1", "widthPx": 800, "heightPx": 1200 },
                { "name": "places/p/photos/land1", "widthPx": 1600, "heightPx": 900 },
                { "name": "places/p/photos/land2", "widthPx": 1200, "heightPx": 800 },
                { "name": "places/p/photos/land3", "widthPx": 1400, "heightPx": 1000 },
                { "name": "places/p/photos/port2", "widthPx": 700, "heightPx": 1100 },
                { "name": "places/p/photos/land4", "widthPx": 1000, "heightPx": 700 },
                { "name": "places/p/photos/land5", "widthPx": 1000, "heightPx": 700 }
              ]
            }
            """);

        using var cache = new PlacePhotoCache();
        var service = new GooglePlacePhotoService(
            new HttpClient(handler),
            Options.Create(MapsSettings()),
            Options.Create(RiSettings()),
            cache,
            NullLogger<GooglePlacePhotoService>.Instance);

        var list = await service.GetPhotosMetadataAsync("p", maxPhotos: 6);
        Assert.Equal(6, list.Count);
        Assert.Equal("places/p/photos/land1", list[0].PhotoName);
        Assert.Equal("places/p/photos/land5", list[4].PhotoName);
        Assert.Equal("places/p/photos/port1", list[5].PhotoName);
        Assert.Single(handler.Requests);

        var primary = await service.GetPrimaryPhotoMetadataAsync("p");
        Assert.Equal("places/p/photos/land1", primary?.PhotoName);
        Assert.Single(handler.Requests); // Reuses cached list
    }
}
