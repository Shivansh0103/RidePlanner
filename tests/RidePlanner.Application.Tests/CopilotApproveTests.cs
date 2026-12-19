using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.Commands.ApproveExpeditionDraft;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Tests;

public class CopilotApproveTests
{
    private static readonly Guid TestUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => TestUserId;
    }

    private sealed class FakeUserProfileRepository : IUserProfileRepository
    {
        private readonly UserProfile? _profile;
        public FakeUserProfileRepository(UserProfile? profile) => _profile = profile;
        public void Add(UserProfile profile) { }
        public Task<UserProfile?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult(_profile);
    }

    private sealed class FakeCopilotTripPersistence : ICopilotTripPersistence
    {
        public List<Trip> PersistedTrips { get; } = [];
        public bool SimulateConcurrentRaceWinner { get; set; }

        public Task<Trip?> FindByIdempotencyKeyAsync(
            Guid ownerUserId,
            Guid approvalIdempotencyKey,
            CancellationToken cancellationToken = default)
        {
            var match = PersistedTrips.FirstOrDefault(
                t => t.OwnerUserId == ownerUserId && t.ApprovalIdempotencyKey == approvalIdempotencyKey);
            return Task.FromResult(match);
        }

        public Task<PersistApprovedTripResult> PersistApprovedTripAsync(
            Trip trip,
            CancellationToken cancellationToken = default)
        {
            if (SimulateConcurrentRaceWinner)
            {
                var winner = Trip.Create(
                    trip.OwnerUserId,
                    trip.Name,
                    trip.Description,
                    trip.StartDate,
                    trip.EndDate,
                    trip.ApprovalIdempotencyKey);
                PersistedTrips.Add(winner);
                return Task.FromResult(new PersistApprovedTripResult(Created: false, Trip: winner));
            }

            PersistedTrips.Add(trip);
            return Task.FromResult(new PersistApprovedTripResult(Created: true, Trip: trip));
        }
    }

    private sealed class StubPlaceResolutionService : IPlaceResolutionService
    {
        public Dictionary<string, VerifiedPlaceResult> ById { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PlaceResolutionOutcome> ByQuery { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<PlaceResolutionOutcome> ResolvePlaceAsync(
            string searchQuery,
            string? approximateLocation,
            CancellationToken cancellationToken = default)
        {
            if (ByQuery.TryGetValue(searchQuery, out var outcome))
            {
                return Task.FromResult(outcome);
            }

            return Task.FromResult(new PlaceResolutionOutcome(PlaceResolutionStatus.Unresolved, null, [], "Not found"));
        }

        public Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(
            string placeId,
            CancellationToken cancellationToken = default)
        {
            ById.TryGetValue(placeId, out var verified);
            return Task.FromResult(verified);
        }
    }

    private sealed class StubRouteDistanceService : IRouteDistanceService
    {
        public RouteDistanceResult Result { get; set; } = new(true, 540m, null);
        public IReadOnlyList<VerifiedWaypoint>? LastWaypoints { get; private set; }

        public Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
            IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
            CancellationToken cancellationToken = default)
        {
            LastWaypoints = orderedWaypoints;
            return Task.FromResult(Result);
        }
    }

    private static ExpeditionDraftDto CreateDraftPayload() => new(
        SchemaVersion: "1.0",
        DraftId: Guid.NewGuid(),
        Revision: 2,
        Metadata: new DraftMetadataDto(
            "Delhi to Manali",
            "Mountain ride",
            new DateOnly(2026, 6, 15),
            new DateOnly(2026, 6, 17),
            "INR",
            "AdventureMotorcycle"),
        Stops:
        [
            new DraftStopDto(
                "stop-1", 1, 1, "Delhi Start", "India Gate", "New Delhi",
                TripStopCategory.Checkpoint, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), "05:30 AM",
                PlaceResolutionStatus.Resolved,
                new VerifiedPlaceDto("ChIJ_Delhi", "Tampered Display", "TAMPERED CLIENT ADDRESS", 1.111, 2.222),
                []),
            new DraftStopDto(
                "stop-2", 2, 1, "Manali Stay", "Manali HP", "Manali",
                TripStopCategory.Hotel, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), "Check in",
                PlaceResolutionStatus.Resolved,
                new VerifiedPlaceDto("ChIJ_Manali", "Tampered Manali", "TAMPERED MANALI ADDRESS", 3.333, 4.444),
                [])
        ],
        Accommodations:
        [
            new DraftAccommodationDto("stay-1", "stop-2", "Manali Homestay", AccommodationType.Homestay, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), 3000m, "Parking")
        ],
        BudgetAllocations: new DraftBudgetAllocationsDto(
            15000m,
            [
                new DraftBudgetEstimateDto(BudgetCategoryType.Accommodation, "Lodging", 3000m),
                new DraftBudgetEstimateDto(BudgetCategoryType.Food, "Meals", 2500m)
            ]),
        FuelContext: new DraftFuelContextDto(
            FuelContextStatus.Computed,
            AuthoritativeRouteDistanceKm: 99999m, // tampered client value
            VehicleMileageKmPerLitre: 30m,
            FuelPricePerLitre: 100m,
            EstimatedFuelLitres: 999m,          // tampered client value
            EstimatedFuelCost: 99999m,          // tampered client value
            Notes: null),
        Checklist: new DraftChecklistDto([
            new DraftChecklistCategoryDto("Documents", [new DraftChecklistItemDto("Carry permit copy", true)]),
            new DraftChecklistCategoryDto("High Altitude", [new DraftChecklistItemDto("Thermal liner", true)])
        ]),
        ResolutionStatus: new DraftResolutionSummaryDto(OverallResolutionStatus.Resolved, 2, 0, 0),
        Warnings: []);

    [Fact]
    public async Task Approve_OverwritesTamperedLocationsAndFuel_PreventsAccommodationDoubleCount_AndPersistsAtomically()
    {
        var persistence = new FakeCopilotTripPersistence();
        var places = new StubPlaceResolutionService();
        places.ById["ChIJ_Delhi"] = new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Authoritative Delhi Address", 28.6129, 77.2295);
        places.ById["ChIJ_Manali"] = new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Authoritative Manali Address", 32.2432, 77.1892);

        var routes = new StubRouteDistanceService { Result = new RouteDistanceResult(true, 540m, null) };
        var handler = new ApproveExpeditionDraftCommandHandler(
            persistence,
            places,
            routes,
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var requestId = Guid.NewGuid();
        var result = await handler.Handle(new ApproveExpeditionDraftCommand(requestId, CreateDraftPayload()));

        Assert.True(result.Created);
        Assert.Single(persistence.PersistedTrips);

        var savedTrip = persistence.PersistedTrips[0];
        Assert.Equal(requestId, savedTrip.ApprovalIdempotencyKey);
        Assert.Equal(2, savedTrip.Stops.Count);

        // Authoritative Google Places data replaced tampered client strings/coords.
        var delhiStop = savedTrip.Stops.Single(s => s.PlaceId == "ChIJ_Delhi");
        Assert.Equal("Authoritative Delhi Address", delhiStop.FormattedAddress);
        Assert.Equal(28.6129, delhiStop.Latitude);
        Assert.Equal(77.2295, delhiStop.Longitude);

        // Recomputed deterministic fuel (540 / 30 * 100 = 1800), not tampered 99999.
        var fuelEstimate = savedTrip.Budget.Estimates.Single(e => e.Category == BudgetCategoryType.Fuel);
        Assert.Equal(1800.00m, fuelEstimate.EstimatedAmount);

        // Accommodation synced once (3000) without double-counting matching 3000 non-fuel accommodation row.
        var accommodationEstimates = savedTrip.Budget.Estimates.Where(e => e.Category == BudgetCategoryType.Accommodation).ToList();
        Assert.Single(accommodationEstimates);
        Assert.Equal(3000m, accommodationEstimates[0].EstimatedAmount);

        // Checklist includes defaults + merged items.
        Assert.Contains(savedTrip.ChecklistCategories, c => c.Name == "Documents" && c.Items.Any(i => i.Title == "Carry permit copy"));
        Assert.Contains(savedTrip.ChecklistCategories, c => c.Name == "High Altitude" && c.Items.Any(i => i.Title == "Thermal liner"));
    }

    [Fact]
    public async Task Approve_WhenPlaceIdFailsServerVerification_Throws422AndPersistsNothing()
    {
        var persistence = new FakeCopilotTripPersistence();
        var places = new StubPlaceResolutionService();
        places.ById["ChIJ_Delhi"] = new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Authoritative Delhi", 28.6129, 77.2295);
        // ChIJ_Manali intentionally missing/forged.

        var handler = new ApproveExpeditionDraftCommandHandler(
            persistence,
            places,
            new StubRouteDistanceService(),
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var ex = await Assert.ThrowsAsync<CopilotInvalidOutputException>(() =>
            handler.Handle(new ApproveExpeditionDraftCommand(Guid.NewGuid(), CreateDraftPayload())));

        Assert.True(ex.Errors.ContainsKey("stops[1]"));
        Assert.Empty(persistence.PersistedTrips);
    }

    [Fact]
    public async Task Approve_WhenRoutesUnavailable_PersistsTripWithoutFabricatingFuelEstimate()
    {
        var persistence = new FakeCopilotTripPersistence();
        var places = new StubPlaceResolutionService();
        places.ById["ChIJ_Delhi"] = new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Authoritative Delhi", 28.6129, 77.2295);
        places.ById["ChIJ_Manali"] = new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Authoritative Manali", 32.2432, 77.1892);

        var routes = new StubRouteDistanceService { Result = new RouteDistanceResult(false, null, "Routes unavailable") };
        var handler = new ApproveExpeditionDraftCommandHandler(
            persistence,
            places,
            routes,
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var result = await handler.Handle(new ApproveExpeditionDraftCommand(Guid.NewGuid(), CreateDraftPayload()));

        Assert.True(result.Created);
        var savedTrip = persistence.PersistedTrips[0];
        Assert.DoesNotContain(savedTrip.Budget.Estimates, e => e.Category == BudgetCategoryType.Fuel);
    }

    [Fact]
    public async Task Approve_SequentialAndConcurrentReplay_ReturnsExistingTripIdempotently()
    {
        var persistence = new FakeCopilotTripPersistence();
        var places = new StubPlaceResolutionService();
        places.ById["ChIJ_Delhi"] = new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Authoritative Delhi", 28.6129, 77.2295);
        places.ById["ChIJ_Manali"] = new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Authoritative Manali", 32.2432, 77.1892);

        var handler = new ApproveExpeditionDraftCommandHandler(
            persistence,
            places,
            new StubRouteDistanceService(),
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var requestId = Guid.NewGuid();
        var first = await handler.Handle(new ApproveExpeditionDraftCommand(requestId, CreateDraftPayload()));
        var replay = await handler.Handle(new ApproveExpeditionDraftCommand(requestId, CreateDraftPayload()));

        Assert.True(first.Created);
        Assert.False(replay.Created);
        Assert.Equal(first.Trip.Id, replay.Trip.Id);
        Assert.Single(persistence.PersistedTrips);

        // Also simulate concurrent race winner recovery from persistence layer.
        persistence.SimulateConcurrentRaceWinner = true;
        var raceResult = await handler.Handle(new ApproveExpeditionDraftCommand(Guid.NewGuid(), CreateDraftPayload()));
        Assert.False(raceResult.Created);
    }

    [Fact]
    public void ApproveValidator_RejectsTamperedFuelEstimateAndDuplicateStopLink()
    {
        var validator = new ApproveExpeditionDraftCommandValidator();
        var draft = CreateDraftPayload() with
        {
            BudgetAllocations = new DraftBudgetAllocationsDto(
                15000m,
                [new DraftBudgetEstimateDto(BudgetCategoryType.Fuel, "Tampered Fuel", 500m)]),
            Accommodations =
            [
                new DraftAccommodationDto("stay-1", "stop-2", "Stay 1", AccommodationType.Hotel, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 16), 1000m, null),
                new DraftAccommodationDto("stay-2", "stop-2", "Stay 2", AccommodationType.Hostel, new DateOnly(2026, 6, 16), new DateOnly(2026, 6, 17), 1000m, null)
            ]
        };

        var result = validator.Validate(new ApproveExpeditionDraftCommand(Guid.NewGuid(), draft));
        Assert.False(result.IsValid);
    }
}
