using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.Commands.GenerateExpeditionDraft;
using RidePlanner.Application.Features.Copilot.Commands.RefineExpeditionDraft;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Tests;

public class CopilotGenerateAndRefineTests
{
    private static readonly Guid TestUserId = Guid.Parse("77777777-7777-7777-7777-777777777777");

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

    private sealed class StubDraftGenerator : IExpeditionDraftGenerator
    {
        public AiDraftGenerationRequest? LastGenerateRequest { get; private set; }
        public AiDraftRefinementRequest? LastRefineRequest { get; private set; }
        public AiRawExpeditionDraft NextRawDraft { get; set; } = CreateValidRawDraft();

        public Task<AiDraftGenerationResult> GenerateAsync(
            AiDraftGenerationRequest request,
            CancellationToken cancellationToken = default)
        {
            LastGenerateRequest = request;
            return Task.FromResult(new AiDraftGenerationResult(NextRawDraft, "Gemini", "gemini-2.5-flash", 0, false, 100, 300));
        }

        public Task<AiDraftGenerationResult> RefineAsync(
            AiDraftRefinementRequest request,
            CancellationToken cancellationToken = default)
        {
            LastRefineRequest = request;
            return Task.FromResult(new AiDraftGenerationResult(NextRawDraft, "Gemini", "gemini-2.5-flash", 0, false, 120, 320));
        }
    }

    private sealed class StubPlaceResolutionService : IPlaceResolutionService
    {
        public Dictionary<string, PlaceResolutionOutcome> ByQuery { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, VerifiedPlaceResult> ById { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int ResolveCallCount { get; private set; }
        public int VerifyCallCount { get; private set; }

        public Task<PlaceResolutionOutcome> ResolvePlaceAsync(
            string searchQuery,
            string? approximateLocation,
            CancellationToken cancellationToken = default)
        {
            ResolveCallCount++;
            if (ByQuery.TryGetValue(searchQuery, out var outcome))
            {
                return Task.FromResult(outcome);
            }

            return Task.FromResult(new PlaceResolutionOutcome(
                PlaceResolutionStatus.Unresolved,
                null,
                [],
                $"Could not resolve '{searchQuery}'."));
        }

        public Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(
            string placeId,
            CancellationToken cancellationToken = default)
        {
            VerifyCallCount++;
            ById.TryGetValue(placeId, out var verified);
            return Task.FromResult(verified);
        }
    }

    private sealed class StubRouteDistanceService : IRouteDistanceService
    {
        public RouteDistanceResult Result { get; set; } = new(true, 540.5m, null);
        public int CallCount { get; private set; }

        public Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
            IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(Result);
        }
    }

    private static AiRawExpeditionDraft CreateValidRawDraft()
    {
        var start = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        var end = start.AddDays(2);
        return new AiRawExpeditionDraft(
            Metadata: new AiRawMetadata(
                "Delhi to Manali Escape",
                "Weekend mountain motorcycle run",
                start,
                end,
                "AdventureMotorcycle"),
            Stops:
            [
                new AiRawStop("stop-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "New Delhi", TripStopCategory.Checkpoint, start, start, "05:30 start"),
                new AiRawStop("stop-2", 2, 1, "Manali Base", "Manali, Himachal Pradesh", "Manali, HP", TripStopCategory.Hotel, start, end, "Stay 2 nights")
            ],
            Accommodations:
            [
                new AiRawAccommodation("stay-1", "stop-2", "Manali Rider Homestay", AccommodationType.Homestay, start, end, 3200m, "Bike parking")
            ],
            BudgetAllocations: new AiRawBudgetAllocations(
                15000m,
                [
                    new AiRawBudgetEstimate(BudgetCategoryType.Accommodation, "Homestay", 3200m),
                    new AiRawBudgetEstimate(BudgetCategoryType.Food, "Meals", 2500m)
                ]),
            Checklist: new AiRawChecklist([
                new AiRawChecklistCategory("Gear", [new AiRawChecklistItem("Rain liner", true)])
            ]));
    }

    [Fact]
    public async Task GenerateExpeditionDraft_ResolvesPlaces_ComputesFuel_AndReturnsVersionedDraft()
    {
        var profile = UserProfile.CreateDefault(TestUserId);
        profile.UpdatePreferences("INR", DistanceUnit.Kilometers, "Himalayan 450", 17m, 30m);

        var generator = new StubDraftGenerator();
        var places = new StubPlaceResolutionService();
        places.ByQuery["India Gate, New Delhi"] = new PlaceResolutionOutcome(
            PlaceResolutionStatus.Resolved,
            new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Kartavya Path, New Delhi", 28.6129, 77.2295),
            [],
            null);
        places.ByQuery["Manali, Himachal Pradesh"] = new PlaceResolutionOutcome(
            PlaceResolutionStatus.Resolved,
            new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Manali, HP 175131, India", 32.2432, 77.1892),
            [],
            null);

        var routes = new StubRouteDistanceService { Result = new RouteDistanceResult(true, 540.0m, null) };

        var handler = new GenerateExpeditionDraftCommandHandler(
            generator,
            places,
            routes,
            new FakeUserProfileRepository(profile),
            new FakeCurrentUserService());

        var draft = await handler.Handle(new GenerateExpeditionDraftCommand(
            Prompt: "Plan a 3 day motorcycle ride from Delhi to Manali under 15000 INR",
            FuelPricePerLitre: 100m));

        Assert.Equal("1.0", draft.SchemaVersion);
        Assert.Equal(1, draft.Revision);
        Assert.Equal("INR", draft.Metadata.CurrencyCode);
        Assert.Equal(OverallResolutionStatus.Resolved, draft.ResolutionStatus.Overall);
        Assert.Equal(2, draft.ResolutionStatus.ResolvedStopCount);
        Assert.Equal(FuelContextStatus.Computed, draft.FuelContext.Status);
        Assert.Equal(540.0m, draft.FuelContext.AuthoritativeRouteDistanceKm);
        Assert.Equal(1800.00m, draft.FuelContext.EstimatedFuelCost);
        Assert.Empty(draft.Warnings);
    }

    [Fact]
    public async Task GenerateExpeditionDraft_PartialPlaceResolution_FlagsAmbiguous_AndKeepsFuelPending()
    {
        var generator = new StubDraftGenerator();
        var places = new StubPlaceResolutionService();
        places.ByQuery["India Gate, New Delhi"] = new PlaceResolutionOutcome(
            PlaceResolutionStatus.Resolved,
            new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "New Delhi, India", 28.6129, 77.2295),
            [],
            null);
        places.ByQuery["Manali, Himachal Pradesh"] = new PlaceResolutionOutcome(
            PlaceResolutionStatus.Ambiguous,
            null,
            [
                new VerifiedPlaceResult("ChIJ_M1", "Old Manali", "Old Manali, HP", 32.25, 77.18),
                new VerifiedPlaceResult("ChIJ_M2", "New Manali", "Mall Road, Manali, HP", 32.24, 77.19)
            ],
            "Multiple matches found.");

        var routes = new StubRouteDistanceService();

        var handler = new GenerateExpeditionDraftCommandHandler(
            generator,
            places,
            routes,
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var draft = await handler.Handle(new GenerateExpeditionDraftCommand(
            Prompt: "3-day ride from Delhi to Manali"));

        Assert.Equal(OverallResolutionStatus.Partial, draft.ResolutionStatus.Overall);
        Assert.Equal(1, draft.ResolutionStatus.ResolvedStopCount);
        Assert.Equal(1, draft.ResolutionStatus.AmbiguousStopCount);
        Assert.Equal(FuelContextStatus.PendingRoute, draft.FuelContext.Status);
        Assert.Null(draft.FuelContext.AuthoritativeRouteDistanceKm);
        Assert.Null(draft.FuelContext.EstimatedFuelCost);
        Assert.Equal(0, routes.CallCount);
        Assert.Contains(draft.Warnings, w => w.Code == "PLACE_AMBIGUOUS");
        Assert.Contains(draft.Warnings, w => w.Code == "FUEL_PENDING");
    }

    [Fact]
    public async Task GenerateExpeditionDraft_WhenDurationExceeds30Days_ThrowsCopilotInvalidOutputException()
    {
        var generator = new StubDraftGenerator
        {
            NextRawDraft = CreateValidRawDraft() with
            {
                Metadata = new AiRawMetadata("Too Long", "45 days", new DateOnly(2026, 6, 1), new DateOnly(2026, 7, 16), null)
            }
        };

        var handler = new GenerateExpeditionDraftCommandHandler(
            generator,
            new StubPlaceResolutionService(),
            new StubRouteDistanceService(),
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        await Assert.ThrowsAsync<CopilotInvalidOutputException>(() =>
            handler.Handle(new GenerateExpeditionDraftCommand("Plan a 45 day cross country tour")));
    }

    [Fact]
    public async Task RefineExpeditionDraft_IncrementsRevision_ReverifiesUnchangedStop_AndResolvesNewStop()
    {
        var delhiPlace = new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "New Delhi, India", 28.6129, 77.2295);
        var manaliPlace = new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Manali, HP", 32.2432, 77.1892);
        var kasolPlace = new VerifiedPlaceResult("ChIJ_Kasol", "Kasol", "Kasol, HP", 32.0100, 77.3150);

        var places = new StubPlaceResolutionService();
        places.ById["ChIJ_Delhi"] = delhiPlace;
        places.ById["ChIJ_Manali"] = manaliPlace;
        places.ByQuery["Kasol, Himachal Pradesh"] = new PlaceResolutionOutcome(PlaceResolutionStatus.Resolved, kasolPlace, [], null);

        var generator = new StubDraftGenerator
        {
            NextRawDraft = new AiRawExpeditionDraft(
                new AiRawMetadata("Delhi to Manali via Kasol", "Refined route", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), "AdventureMotorcycle"),
                [
                    new AiRawStop("stop-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "New Delhi", TripStopCategory.Checkpoint, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), null),
                    new AiRawStop("stop-3", 2, 1, "Kasol Detour", "Kasol, Himachal Pradesh", "Kasol, HP", TripStopCategory.Attraction, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), "Lunch"),
                    new AiRawStop("stop-2", 3, 2, "Manali Base", "Manali, Himachal Pradesh", "Manali, HP", TripStopCategory.Hotel, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), null)
                ],
                [],
                new AiRawBudgetAllocations(16000m, [new AiRawBudgetEstimate(BudgetCategoryType.Food, "Meals", 3000m)]),
                new AiRawChecklist([]))
        };

        var currentDraft = new ExpeditionDraftDto(
            SchemaVersion: "1.0",
            DraftId: Guid.NewGuid(),
            Revision: 1,
            Metadata: new DraftMetadataDto("Delhi to Manali Escape", "Weekend", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), "INR", null),
            Stops:
            [
                new DraftStopDto("stop-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "New Delhi", TripStopCategory.Checkpoint, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), null, PlaceResolutionStatus.Resolved, new VerifiedPlaceDto("ChIJ_Delhi", "India Gate", "New Delhi, India", 28.6129, 77.2295), []),
                new DraftStopDto("stop-2", 2, 1, "Manali Base", "Manali, Himachal Pradesh", "Manali, HP", TripStopCategory.Hotel, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), null, PlaceResolutionStatus.Resolved, new VerifiedPlaceDto("ChIJ_Manali", "Manali", "Manali, HP", 32.2432, 77.1892), [])
            ],
            Accommodations: [],
            BudgetAllocations: new DraftBudgetAllocationsDto(15000m, []),
            FuelContext: new DraftFuelContextDto(FuelContextStatus.Computed, 540m, 30m, 100m, 18m, 1800m, null),
            Checklist: new DraftChecklistDto([]),
            ResolutionStatus: new DraftResolutionSummaryDto(OverallResolutionStatus.Resolved, 2, 0, 0),
            Warnings: []);

        var routes = new StubRouteDistanceService { Result = new RouteDistanceResult(true, 600m, null) };
        var handler = new RefineExpeditionDraftCommandHandler(
            generator,
            places,
            routes,
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var refined = await handler.Handle(new RefineExpeditionDraftCommand(currentDraft, "Add a lunch stop in Kasol"));

        Assert.Equal(currentDraft.DraftId, refined.DraftId);
        Assert.Equal(2, refined.Revision);
        Assert.Equal(3, refined.Stops.Count);
        Assert.Equal(2, places.VerifyCallCount); // Re-verified stop-1 and stop-2 by PlaceId
        Assert.Equal(1, places.ResolveCallCount); // Resolved only new stop-3
        Assert.Equal(600m, refined.FuelContext.AuthoritativeRouteDistanceKm);
        Assert.Equal(2000.00m, refined.FuelContext.EstimatedFuelCost);
    }

    [Fact]
    public void Validators_Reject_TooShortPrompt_And_UnsupportedSchemaVersion()
    {
        var generateValidator = new GenerateExpeditionDraftCommandValidator();
        var genResult = generateValidator.Validate(new GenerateExpeditionDraftCommand("short"));
        Assert.False(genResult.IsValid);

        var refineValidator = new RefineExpeditionDraftCommandValidator();
        var badDraft = new ExpeditionDraftDto(
            "9.9",
            Guid.NewGuid(),
            1,
            new DraftMetadataDto("Valid Name", null, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), "INR", null),
            [],
            [],
            new DraftBudgetAllocationsDto(null, []),
            new DraftFuelContextDto(FuelContextStatus.PendingRoute, null, null, null, null, null, null),
            new DraftChecklistDto([]),
            new DraftResolutionSummaryDto(OverallResolutionStatus.Unresolved, 0, 0, 0),
            []);

        var refResult = refineValidator.Validate(new RefineExpeditionDraftCommand(badDraft, "Make day 1 shorter"));
        Assert.False(refResult.IsValid);
    }

    [Fact]
    public async Task GenerateExpeditionDraft_WhenAiReturnsPastDates_ShiftsForwardPreservingDurationAndAddsWarning()
    {
        var generator = new StubDraftGenerator
        {
            NextRawDraft = new AiRawExpeditionDraft(
                new AiRawMetadata("Delhi to Agra Bike Ride", "2-day heritage ride", new DateOnly(2024, 3, 10), new DateOnly(2024, 3, 11), "AdventureMotorcycle"),
                [
                    new AiRawStop("stop-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "New Delhi", TripStopCategory.Checkpoint, new DateOnly(2024, 3, 10), new DateOnly(2024, 3, 10), null),
                    new AiRawStop("stop-2", 2, 2, "Agra Base", "Taj Mahal, Agra", "Agra", TripStopCategory.Attraction, new DateOnly(2024, 3, 11), new DateOnly(2024, 3, 11), null)
                ],
                [
                    new AiRawAccommodation("stay-1", "stop-2", "Agra Stay", AccommodationType.Hotel, new DateOnly(2024, 3, 10), new DateOnly(2024, 3, 11), 2200m, null)
                ],
                new AiRawBudgetAllocations(8000m, []),
                new AiRawChecklist([]))
        };

        var handler = new GenerateExpeditionDraftCommandHandler(
            generator,
            new StubPlaceResolutionService(),
            new StubRouteDistanceService(),
            new FakeUserProfileRepository(null),
            new FakeCurrentUserService());

        var preferredStart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var draft = await handler.Handle(new GenerateExpeditionDraftCommand(
            Prompt: "2 day Delhi to Agra bike ride",
            PreferredStartDate: preferredStart));

        Assert.Equal(preferredStart, draft.Metadata.StartDate);
        Assert.Equal(preferredStart.AddDays(1), draft.Metadata.EndDate);
        Assert.Equal(preferredStart, draft.Stops[0].ArrivalDate);
        Assert.Equal(preferredStart.AddDays(1), draft.Stops[1].ArrivalDate);
        Assert.Equal(preferredStart, draft.Accommodations[0].CheckInDate);
        Assert.Equal(preferredStart.AddDays(1), draft.Accommodations[0].CheckOutDate);
        Assert.Contains(draft.Warnings, w => w.Code == "DATE_ADJUSTED_TO_FUTURE");
    }
}
