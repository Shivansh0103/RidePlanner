using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Infrastructure.Copilot;

namespace RidePlanner.Api.IntegrationTests;

public class GooglePlacesAndRoutesServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];

        public void Enqueue(HttpStatusCode statusCode, string body)
        {
            _responses.Enqueue((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            }));
        }

        public void EnqueueDelayTimeout()
        {
            _responses.Enqueue(async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.Content is not null)
            {
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No queued HTTP response.");
            }

            return await _responses.Dequeue()(request, cancellationToken);
        }
    }

    private static GoogleMapsServerSettings CreateConfiguredSettings() => new()
    {
        ApiKey = "server-maps-key-test",
        PlacesBaseUrl = "https://places.googleapis.com",
        RoutesBaseUrl = "https://routes.googleapis.com",
        PerRequestTimeoutSeconds = 5,
        CacheTtlMinutes = 15,
        MaxCandidates = 3
    };

    [Fact]
    public async Task ResolvePlaceAsync_WhenServerKeyMissing_ReturnsUnresolvedWithoutHttpCall()
    {
        var handler = new StubHttpMessageHandler();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GooglePlacesResolutionService(
            new HttpClient(handler),
            Options.Create(new GoogleMapsServerSettings { ApiKey = "" }),
            cache,
            NullLogger<GooglePlacesResolutionService>.Instance);

        var outcome = await service.ResolvePlaceAsync("Manali, HP", "Himachal Pradesh");

        Assert.Equal(PlaceResolutionStatus.Unresolved, outcome.Status);
        Assert.Null(outcome.ResolvedPlace);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ResolvePlaceAsync_ExactPrimaryMatchAmongSubResults_ReturnsResolved_AndCaches()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "places": [
                {
                  "id": "ChIJ_IndiaGate",
                  "displayName": { "text": "India Gate" },
                  "formattedAddress": "Kartavya Path, India Gate, New Delhi, Delhi 110001, India",
                  "location": { "latitude": 28.6129, "longitude": 77.2295 }
                },
                {
                  "id": "ChIJ_IndiaGateMetro",
                  "displayName": { "text": "India Gate Lawns" },
                  "formattedAddress": "New Delhi, India",
                  "location": { "latitude": 28.6135, "longitude": 77.2300 }
                }
              ]
            }
            """);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GooglePlacesResolutionService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GooglePlacesResolutionService>.Instance);

        var first = await service.ResolvePlaceAsync("India Gate, New Delhi", "New Delhi, India");
        var second = await service.ResolvePlaceAsync("India Gate, New Delhi", "New Delhi, India");

        Assert.Single(handler.Requests);
        var req = handler.Requests[0];
        Assert.Equal("https://places.googleapis.com/v1/places:searchText", req.RequestUri?.ToString());
        Assert.Equal("server-maps-key-test", req.Headers.GetValues("X-Goog-Api-Key").Single());
        Assert.Equal("places.id,places.displayName,places.formattedAddress,places.location", req.Headers.GetValues("X-Goog-FieldMask").Single());

        Assert.Equal(PlaceResolutionStatus.Resolved, first.Status);
        Assert.NotNull(first.ResolvedPlace);
        Assert.Equal("ChIJ_IndiaGate", first.ResolvedPlace!.PlaceId);
        Assert.Equal(28.6129, first.ResolvedPlace.Latitude);
        Assert.Equal(PlaceResolutionStatus.Resolved, second.Status);
    }

    [Fact]
    public async Task ResolvePlaceAsync_CompetingCandidates_ReturnsAmbiguousWithCandidates()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "places": [
                {
                  "id": "ChIJ_CampA",
                  "displayName": { "text": "Sarchu Eco Tent Camp" },
                  "formattedAddress": "Leh-Manali Hwy, Sarchu, HP",
                  "location": { "latitude": 32.905, "longitude": 77.584 }
                },
                {
                  "id": "ChIJ_CampB",
                  "displayName": { "text": "Sarchu Alpine Luxury Camp" },
                  "formattedAddress": "Sarchu Plains, HP",
                  "location": { "latitude": 32.910, "longitude": 77.589 }
                }
              ]
            }
            """);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GooglePlacesResolutionService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GooglePlacesResolutionService>.Instance);

        var outcome = await service.ResolvePlaceAsync("Sarchu Camp", "Himachal Pradesh");

        Assert.Equal(PlaceResolutionStatus.Ambiguous, outcome.Status);
        Assert.Null(outcome.ResolvedPlace);
        Assert.Equal(2, outcome.Candidates.Count);
        Assert.NotNull(outcome.WarningMessage);
    }

    [Fact]
    public async Task ResolvePlaceAsync_WhenGoogleReturns500_DegradesGracefullyToUnresolved()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.InternalServerError, """{"error":"boom"}""");

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GooglePlacesResolutionService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GooglePlacesResolutionService>.Instance);

        var outcome = await service.ResolvePlaceAsync("Pangong Tso", "Ladakh");

        Assert.Equal(PlaceResolutionStatus.Unresolved, outcome.Status);
        Assert.Null(outcome.ResolvedPlace);
        Assert.NotNull(outcome.WarningMessage);
    }

    [Fact]
    public async Task VerifyPlaceByIdAsync_ValidId_ReturnsAuthoritativePlace_AndInvalidReturnsNull()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "id": "ChIJ_Leh",
              "displayName": { "text": "Leh" },
              "formattedAddress": "Leh, Ladakh 194101, India",
              "location": { "latitude": 34.1526, "longitude": 77.5771 }
            }
            """);
        handler.Enqueue(HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND"}}""");

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GooglePlacesResolutionService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GooglePlacesResolutionService>.Instance);

        var verified = await service.VerifyPlaceByIdAsync("ChIJ_Leh");
        var cachedVerified = await service.VerifyPlaceByIdAsync("ChIJ_Leh");
        var missing = await service.VerifyPlaceByIdAsync("Fake_Place_Id");

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://places.googleapis.com/v1/places/ChIJ_Leh", handler.Requests[0].RequestUri?.ToString());
        Assert.Equal("id,displayName,formattedAddress,location", handler.Requests[0].Headers.GetValues("X-Goog-FieldMask").Single());

        Assert.NotNull(verified);
        Assert.Equal("Leh, Ladakh 194101, India", verified!.FormattedAddress);
        Assert.Equal(34.1526, verified.Latitude);
        Assert.Equal(verified, cachedVerified);
        Assert.Null(missing);
    }

    [Fact]
    public async Task ComputeDrivingDistanceKmAsync_FewerThanTwoWaypoints_ReturnsUnavailable()
    {
        var handler = new StubHttpMessageHandler();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GoogleRoutesDistanceService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GoogleRoutesDistanceService>.Instance);

        var result = await service.ComputeDrivingDistanceKmAsync([
            new VerifiedWaypoint("ChIJ_1", 28.61, 77.22)
        ]);

        Assert.False(result.IsAvailable);
        Assert.Null(result.DistanceKm);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ComputeDrivingDistanceKmAsync_ThreeWaypoints_SendsMinimalFieldMaskAndIntermediates_AndCaches()
    {
        var handler = new StubHttpMessageHandler();
        handler.Enqueue(HttpStatusCode.OK, """
            {
              "routes": [
                { "distanceMeters": 985432 }
              ]
            }
            """);

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GoogleRoutesDistanceService(
            new HttpClient(handler),
            Options.Create(CreateConfiguredSettings()),
            cache,
            NullLogger<GoogleRoutesDistanceService>.Instance);

        var waypoints = new[]
        {
            new VerifiedWaypoint("ChIJ_Delhi", 28.6129, 77.2295),
            new VerifiedWaypoint("ChIJ_Manali", 32.2432, 77.1892),
            new VerifiedWaypoint("ChIJ_Leh", 34.1526, 77.5771)
        };

        var first = await service.ComputeDrivingDistanceKmAsync(waypoints);
        var second = await service.ComputeDrivingDistanceKmAsync(waypoints);

        Assert.Single(handler.Requests);
        var req = handler.Requests[0];
        Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes", req.RequestUri?.ToString());
        Assert.Equal("routes.distanceMeters", req.Headers.GetValues("X-Goog-FieldMask").Single());

        using var bodyDoc = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Equal("ChIJ_Delhi", bodyDoc.RootElement.GetProperty("origin").GetProperty("placeId").GetString());
        Assert.Equal("ChIJ_Leh", bodyDoc.RootElement.GetProperty("destination").GetProperty("placeId").GetString());
        Assert.Equal("ChIJ_Manali", bodyDoc.RootElement.GetProperty("intermediates")[0].GetProperty("placeId").GetString());
        Assert.Equal("DRIVE", bodyDoc.RootElement.GetProperty("travelMode").GetString());

        Assert.True(first.IsAvailable);
        Assert.Equal(985.43m, first.DistanceKm);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task ComputeDrivingDistanceKmAsync_WhenRoutesTimesOut_DegradesGracefullyToUnavailable()
    {
        var handler = new StubHttpMessageHandler();
        handler.EnqueueDelayTimeout();

        var settings = CreateConfiguredSettings();
        settings.PerRequestTimeoutSeconds = 1;

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new GoogleRoutesDistanceService(
            new HttpClient(handler),
            Options.Create(settings),
            cache,
            NullLogger<GoogleRoutesDistanceService>.Instance);

        var result = await service.ComputeDrivingDistanceKmAsync([
            new VerifiedWaypoint("ChIJ_Delhi", 28.61, 77.22),
            new VerifiedWaypoint("ChIJ_Leh", 34.15, 77.57)
        ]);

        Assert.False(result.IsAvailable);
        Assert.Null(result.DistanceKm);
        Assert.NotNull(result.UnavailableReason);
    }
}
