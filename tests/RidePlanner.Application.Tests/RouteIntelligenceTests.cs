using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetPlacePhoto;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripElevation;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripWeather;
using RidePlanner.Application.Features.RouteIntelligence.Services;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Tests;

public class RouteIntelligenceTests
{
    private sealed class FakeCurrentUserService(Guid? userId) : ICurrentUserService
    {
        public Guid? UserId { get; } = userId;
        public string? Email => "rider@test.local";
        public bool IsAuthenticated => UserId.HasValue;
    }

    private sealed class FakeTripRepository(Trip? trip) : ITripRepository
    {
        public void Add(Trip t) => throw new NotImplementedException();
        public Task DeleteAsync(Trip t, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Trip>> GetAllAsync(Guid ownerUserId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<Trip?> GetByIdAsync(Guid id, Guid ownerUserId, CancellationToken ct = default) =>
            Task.FromResult(trip is not null && trip.Id == id && trip.OwnerUserId == ownerUserId ? trip : null);
        public Task<Trip?> GetWithBudgetAsync(Guid id, Guid ownerUserId, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeTripStopRepository(IReadOnlyList<TripStop> stops, bool ownsPlaceId = false) : ITripStopRepository
    {
        public void Add(TripStop tripStop) => throw new NotImplementedException();
        public Task<TripStop?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsForOwnerByPlaceIdAsync(string placeId, Guid ownerUserId, CancellationToken ct = default) =>
            Task.FromResult(ownsPlaceId && stops.Any(s => s.PlaceId == placeId));
        public Task<IReadOnlyList<TripStop>> GetByTripIdAsync(Guid tripId, CancellationToken ct = default) =>
            Task.FromResult(stops);
        public void Remove(TripStop tripStop) => throw new NotImplementedException();
        public Task ReorderAsync(Guid tripId, IReadOnlyList<Guid> orderedStopIds, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakePlacePhotoService(PlacePhotoMetadata? meta, PlacePhotoContent? content) : IPlacePhotoService
    {
        public bool MetadataCalled { get; private set; }

        public Task<PlacePhotoMetadata?> GetPrimaryPhotoMetadataAsync(string placeId, CancellationToken ct = default)
        {
            MetadataCalled = true;
            return Task.FromResult(meta);
        }

        public Task<IReadOnlyList<PlacePhotoMetadata>> GetPhotosMetadataAsync(string placeId, int maxPhotos = 6, CancellationToken ct = default)
        {
            MetadataCalled = true;
            return Task.FromResult<IReadOnlyList<PlacePhotoMetadata>>(meta is null ? [] : [meta]);
        }

        public Task<PlacePhotoContent?> GetPhotoMediaAsync(PlacePhotoMetadata metadata, int maxWidthPx, CancellationToken ct = default) =>
            Task.FromResult(content);
    }

    private sealed class FakeWeatherService(WeatherMatrixResult result) : IWeatherService
    {
        public IReadOnlyList<WeatherStopRequest> LastRequest { get; private set; } = [];

        public Task<WeatherMatrixResult> GetTripWeatherAsync(IReadOnlyList<WeatherStopRequest> stops, CancellationToken ct = default)
        {
            LastRequest = stops;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeElevationService(ElevationQueryResult result) : IElevationService
    {
        public IReadOnlyList<ElevationSamplePoint> LastPoints { get; private set; } = [];

        public Task<ElevationQueryResult> GetElevationsMetersAsync(IReadOnlyList<ElevationSamplePoint> points, CancellationToken ct = default)
        {
            LastPoints = points;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public void WeatherHazardClassifier_DetectsAllExpectedHazards()
    {
        var hazards = WeatherHazardClassifier.Classify(
            tempMinC: -2.5,
            precipitationProbabilityPct: 80,
            precipitationMm: 20,
            maxWindSpeedKmh: 45,
            weatherCode: 73);

        Assert.Contains(WeatherHazardCode.Freezing, hazards);
        Assert.Contains(WeatherHazardCode.HeavyRain, hazards);
        Assert.Contains(WeatherHazardCode.HighWind, hazards);
        Assert.Contains(WeatherHazardCode.SnowOrFog, hazards);
        Assert.Equal("Moderate snow", WeatherHazardClassifier.GetConditionLabel(73));
    }

    [Fact]
    public void WeatherHazardClassifier_ComputesDaylightMinutes()
    {
        var minutes = WeatherHazardClassifier.CalculateDaylightMinutes(
            "2026-06-15T05:20",
            "2026-06-15T19:25");

        Assert.Equal(845, minutes);
    }

    [Fact]
    public void ElevationProfileCalculator_ComputesAscentDescentPeakGradesAndAmsZones()
    {
        var tripId = Guid.NewGuid();
        var samples = new List<ElevationSamplePoint>
        {
            new(32.2432, 77.1892, 0, null, "Manali"),
            new(32.3716, 77.2466, 20, null, "Rohtang"),
            new(32.5735, 77.2470, 50, null, "Keylong"),
            new(32.7580, 77.4290, 90, null, "Baralacha La"),
            new(32.9050, 77.5800, 120, null, "Sarchu")
        };
        var elevations = new List<double?> { 2050, 3978, 3080, 4890, 4290 };

        var profile = ElevationProfileCalculator.BuildProfile(tripId, samples, elevations);

        Assert.True(profile.IsAvailable);
        Assert.Equal(2050, profile.MinElevationMeters);
        Assert.Equal(4890, profile.MaxElevationMeters);
        Assert.Equal("Baralacha La", profile.PeakPoint?.Label);
        // Ascent: (3978-2050) + (4890-3080) = 1928 + 1810 = 3738
        Assert.Equal(3738, profile.TotalAscentMeters);
        // Descent: (3978-3080) + (4890-4290) = 898 + 600 = 1498
        Assert.Equal(1498, profile.TotalDescentMeters);
        Assert.Contains(profile.HighAltitudeZones, z => z.Severity == AltitudeSeverity.Moderate);
        Assert.Contains(profile.HighAltitudeZones, z => z.Severity == AltitudeSeverity.Extreme && z.MaxElevationMeters == 4890);
    }

    [Fact]
    public async Task GetTripWeatherQueryHandler_ReturnsNullForOtherUser()
    {
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var trip = Trip.Create(ownerId, "Ladakh", "Mountain ride", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 20));

        var handler = new GetTripWeatherQueryHandler(
            new FakeTripRepository(trip),
            new FakeTripStopRepository([]),
            new FakeWeatherService(new WeatherMatrixResult(false, [], [])),
            new FakeCurrentUserService(otherUserId));

        var result = await handler.Handle(new GetTripWeatherQuery(trip.Id));

        Assert.Null(result);
    }

    [Fact]
    public async Task GetTripWeatherQueryHandler_EnrichesHazardsAndDaylightForOwner()
    {
        var ownerId = Guid.NewGuid();
        var trip = Trip.Create(ownerId, "Ladakh", "Mountain ride", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 20));
        var stop = TripStop.Create(
            trip.Id,
            "Leh",
            "ChIJleh",
            "Leh, Ladakh",
            34.1526,
            77.5771,
            TripStopCategory.Destination,
            new DateOnly(2026, 6, 18),
            new DateOnly(2026, 6, 19),
            null,
            1);

        var weatherService = new FakeWeatherService(new WeatherMatrixResult(
            true,
            [
                new WeatherStopDayResult(
                    stop.Id,
                    stop.ArrivalDate,
                    WeatherDataSource.TypicalConditions,
                    -1.0,
                    14.5,
                    null,
                    2.4,
                    42.0,
                    3,
                    "2025-06-18T05:18",
                    "2025-06-18T19:40")
            ],
            []));

        var handler = new GetTripWeatherQueryHandler(
            new FakeTripRepository(trip),
            new FakeTripStopRepository([stop]),
            weatherService,
            new FakeCurrentUserService(ownerId));

        var result = await handler.Handle(new GetTripWeatherQuery(trip.Id));

        Assert.NotNull(result);
        Assert.True(result.IsAvailable);
        var item = Assert.Single(result.Items);
        Assert.Equal("Leh", item.StopName);
        Assert.Equal(WeatherDataSource.TypicalConditions, item.Source);
        Assert.Equal("Overcast", item.ConditionLabel);
        Assert.Equal(862, item.DaylightMinutes);
        Assert.Contains(WeatherHazardCode.Freezing, item.Hazards);
        Assert.Contains(WeatherHazardCode.HighWind, item.Hazards);
    }

    [Fact]
    public void GetTripElevationQueryValidator_RejectsMoreThan100Points()
    {
        var validator = new GetTripElevationQueryValidator();
        var points = Enumerable.Range(0, 101)
            .Select(i => new ElevationPointInput(28.0 + i * 0.01, 77.0))
            .ToList();

        var validation = validator.Validate(new GetTripElevationQuery(Guid.NewGuid(), points));

        Assert.False(validation.IsValid);
    }

    [Fact]
    public async Task GetTripElevationQueryHandler_FallsBackToTripStopsWhenNoPathSupplied()
    {
        var ownerId = Guid.NewGuid();
        var trip = Trip.Create(ownerId, "Hills", "Test", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 2));
        var stop1 = TripStop.Create(trip.Id, "Manali", "p1", "Manali", 32.24, 77.18, TripStopCategory.Checkpoint, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 1), null, 1);
        var stop2 = TripStop.Create(trip.Id, "Solang", "p2", "Solang", 32.31, 77.15, TripStopCategory.Attraction, new DateOnly(2026, 6, 2), new DateOnly(2026, 6, 2), null, 2);

        var elevationService = new FakeElevationService(new ElevationQueryResult(true, [2050, 2560]));
        var handler = new GetTripElevationQueryHandler(
            new FakeTripRepository(trip),
            new FakeTripStopRepository([stop1, stop2]),
            elevationService,
            new FakeCurrentUserService(ownerId));

        var result = await handler.Handle(new GetTripElevationQuery(trip.Id));

        Assert.NotNull(result);
        Assert.True(result.IsAvailable);
        Assert.Equal(2, elevationService.LastPoints.Count);
        Assert.Equal(510, result.TotalAscentMeters);
    }

    [Theory]
    [InlineData(300, false)]
    [InlineData(400, true)]
    [InlineData(640, true)]
    [InlineData(1000, true)]
    [InlineData(1200, false)]
    public void GetPlacePhotoQueryValidator_EnforcesWidthAllowlist(int width, bool expectedValid)
    {
        var validator = new GetPlacePhotoQueryValidator();
        var result = validator.Validate(new GetPlacePhotoQuery("ChIJleh_123", width));
        Assert.Equal(expectedValid, result.IsValid);
    }

    [Fact]
    public async Task GetPlacePhotoQueryHandler_BlocksNonOwnedPlaceIdWithoutCallingGoogle()
    {
        var photoService = new FakePlacePhotoService(null, null);
        var handler = new GetPlacePhotoQueryHandler(
            new FakeTripStopRepository([], ownsPlaceId: false),
            photoService,
            new FakeCurrentUserService(Guid.NewGuid()));

        var result = await handler.Handle(new GetPlacePhotoQuery("ChIJother", 640));

        Assert.Equal(PlacePhotoOutcomeStatus.NotOwned, result.Status);
        Assert.False(photoService.MetadataCalled);
    }

    [Fact]
    public async Task GetPlacePhotoQueryHandler_ReturnsFoundForOwnedPlaceId()
    {
        var ownerId = Guid.NewGuid();
        var trip = Trip.Create(ownerId, "Leh", "Test", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 2));
        var stop = TripStop.Create(trip.Id, "Leh", "ChIJleh", "Leh", 34.15, 77.57, TripStopCategory.Destination, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 2), null, 1);
        var meta = new PlacePhotoMetadata("places/ChIJleh/photos/abc", "Rider A", "https://maps.google.com", 1200, 800);
        var content = new PlacePhotoContent([1, 2, 3], "image/jpeg", "Rider A", "https://maps.google.com");

        var handler = new GetPlacePhotoQueryHandler(
            new FakeTripStopRepository([stop], ownsPlaceId: true),
            new FakePlacePhotoService(meta, content),
            new FakeCurrentUserService(ownerId));

        var result = await handler.Handle(new GetPlacePhotoQuery("ChIJleh", 640));

        Assert.Equal(PlacePhotoOutcomeStatus.Found, result.Status);
        Assert.Equal("image/jpeg", result.Content?.ContentType);
        Assert.Equal("Rider A", result.Content?.AttributionText);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void GetPlacePhotoQueryValidator_EnforcesPhotoIndexBounds(int index, bool expectedValid)
    {
        var validator = new GetPlacePhotoQueryValidator();
        var result = validator.Validate(new GetPlacePhotoQuery("ChIJleh_123", 640, index));
        Assert.Equal(expectedValid, result.IsValid);
    }
}
