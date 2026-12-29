using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Entities.Checklist;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Tests;

public class CopilotApplyEditsTests
{
    private sealed class StubCurrentUser(Guid userId) : ICurrentUserService
    {
        public Guid? UserId { get; } = userId;
        public string? Email => "rider@example.com";
        public bool IsAuthenticated => true;
    }

    private sealed class StubTripRepository(Trip trip) : ITripRepository
    {
        public void Add(Trip t) { }
        public Task<Trip?> GetByIdAsync(Guid id, Guid ownerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<Trip?>(trip.Id == id && trip.OwnerUserId == ownerUserId ? trip : null);
        public Task<Trip?> GetWithBudgetAsync(Guid id, Guid ownerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<Trip?>(trip.Id == id && trip.OwnerUserId == ownerUserId ? trip : null);
        public Task<IReadOnlyList<Trip>> GetAllAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Trip>>([trip]);
        public Task DeleteAsync(Trip t, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubStopRepo(List<TripStop> stops) : ITripStopRepository
    {
        public List<TripStop> AddedStops { get; } = [];
        public List<TripStop> RemovedStops { get; } = [];
        public Task<IReadOnlyList<TripStop>> GetByTripIdAsync(Guid tripId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TripStop>>(stops);
        public Task<TripStop?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<TripStop?>(null);
        public Task<bool> ExistsForOwnerByPlaceIdAsync(string placeId, Guid ownerUserId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public void Add(TripStop tripStop) => AddedStops.Add(tripStop);
        public void Remove(TripStop tripStop) => RemovedStops.Add(tripStop);
        public Task ReorderAsync(Guid tripId, IReadOnlyList<Guid> orderedStopIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubAccommodationRepo(List<Accommodation>? existing = null) : IAccommodationRepository
    {
        public List<Accommodation> AddedAccommodations { get; } = [];
        public Task<IReadOnlyList<Accommodation>> GetByTripIdAsync(Guid tripId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Accommodation>>(existing ?? []);
        public Task<Accommodation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Accommodation?>(null);
        public Task<Accommodation?> GetWithDetailsByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Accommodation?>(null);
        public void Add(Accommodation accommodation) => AddedAccommodations.Add(accommodation);
        public void Remove(Accommodation accommodation) { }
    }

    private sealed class StubChecklistRepo(List<ChecklistCategory> existingCategories) : IChecklistRepository
    {
        public List<ChecklistCategory> AddedCategories { get; } = [];
        public List<ChecklistItem> AddedItems { get; } = [];
        public List<ChecklistItem> RemovedItems { get; } = [];

        public Task<IReadOnlyList<ChecklistCategory>> GetCategoriesByTripIdAsync(Guid tripId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ChecklistCategory>>(existingCategories);
        public Task<ChecklistCategory?> GetCategoryByIdAsync(Guid categoryId, CancellationToken cancellationToken = default) => Task.FromResult<ChecklistCategory?>(null);
        public Task<ChecklistItem?> GetItemByIdAsync(Guid itemId, CancellationToken cancellationToken = default)
            => Task.FromResult(existingCategories.SelectMany(c => c.Items).FirstOrDefault(i => i.Id == itemId));
        public void AddCategory(ChecklistCategory category) => AddedCategories.Add(category);
        public void RemoveCategory(ChecklistCategory category) { }
        public void AddItem(ChecklistItem item) => AddedItems.Add(item);
        public void RemoveItem(ChecklistItem item) => RemovedItems.Add(item);
    }

    private sealed class StubPlaceVerifier(bool returnsVerified = true) : IPlaceResolutionService
    {
        public Task<PlaceResolutionOutcome> ResolvePlaceAsync(string searchQuery, string? approximateLocation, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(string placeId, CancellationToken cancellationToken = default)
            => Task.FromResult(returnsVerified && placeId == "ChIJ_Neemrana"
                ? new VerifiedPlaceResult("ChIJ_Neemrana", "Highway King Neemrana", "Authoritative NH-48, Neemrana, Rajasthan", 27.9888, 76.3883)
                : null);
    }

    private sealed class StubUnitOfWork : IUnitOfWork
    {
        public int SaveCount { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult(1);
        }
    }

    private sealed class StubRouteDistanceService(decimal distanceKm) : IRouteDistanceService
    {
        public Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
            IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new RouteDistanceResult(true, distanceKm, null));
    }

    [Fact]
    public async Task ApplyHandler_VerifiesPlaceServerSide_UpdatesTripBudgetAndChecklistAtomically()
    {
        var userId = Guid.NewGuid();
        var trip = Trip.Create(userId, "Delhi to Jaipur", "Original desc", new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27));
        var existingCategory = new ChecklistCategory(trip.Id, "Documents", 1);
        existingCategory.AddItem("License", 1, false, true);

        var stopRepo = new StubStopRepo([]);
        var checklistRepo = new StubChecklistRepo([existingCategory]);
        var uow = new StubUnitOfWork();

        var handler = new ApplyProposedTripEditsCommandHandler(
            new StubTripRepository(trip),
            stopRepo,
            new StubAccommodationRepo(),
            checklistRepo,
            new StubPlaceVerifier(returnsVerified: true),
            new StubCurrentUser(userId),
            uow);

        var proposed = new ProposedTripEditsDto(
            TripId: trip.Id,
            Summary: "Extend trip and add stop",
            MetadataUpdate: new ProposedTripMetadataEditDto(UpdatedEndDate: new DateOnly(2026, 12, 28)),
            StopsToAdd:
            [
                new DraftStopDto(
                    DraftStopKey: "add-stop-1",
                    Sequence: 1,
                    DayNumber: 1,
                    Name: "Neemrana Breakfast",
                    SearchQuery: "Highway King Neemrana",
                    ApproximateLocation: "Neemrana",
                    Category: TripStopCategory.Food,
                    ArrivalDate: new DateOnly(2026, 12, 26),
                    DepartureDate: new DateOnly(2026, 12, 26),
                    Notes: null,
                    ResolutionStatus: PlaceResolutionStatus.Resolved,
                    // Tampered address/coords must be overwritten by server VerifyPlaceByIdAsync
                    ResolvedPlace: new VerifiedPlaceDto("ChIJ_Neemrana", "Tampered", "Tampered Fake Address", 1.0, 2.0),
                    CandidatePlaces: [])
            ],
            NonFuelEstimatesToAdd:
            [
                new DraftBudgetEstimateDto(BudgetCategoryType.TollsAndPermits, "Expressway Toll", 350m)
            ],
            ChecklistItemsToAdd:
            [
                new ProposedChecklistItemDto("Documents", "License", true), // Duplicate ignored
                new ProposedChecklistItemDto("Documents", "RC Copy", true),
                new ProposedChecklistItemDto("Riding Gear", "Rain Liner", true)
            ]);

        var result = await handler.Handle(new ApplyProposedTripEditsCommand(trip.Id, proposed));

        Assert.True(result.MetadataUpdated);
        Assert.Equal(new DateOnly(2026, 12, 28), trip.EndDate);
        Assert.Equal(1, result.StopsAddedCount);
        Assert.Equal("Authoritative NH-48, Neemrana, Rajasthan", stopRepo.AddedStops[0].FormattedAddress);
        Assert.Equal(27.9888, stopRepo.AddedStops[0].Latitude);
        Assert.Equal(1, result.BudgetEstimatesAddedCount);
        Assert.Equal(350m, trip.Budget!.EstimatedCost);
        Assert.Equal(2, result.ChecklistItemsAddedCount);
        Assert.Single(checklistRepo.AddedItems); // RC Copy added to existing Documents category
        Assert.Single(checklistRepo.AddedCategories); // Riding Gear new category
        Assert.Equal(1, uow.SaveCount);
    }

    [Fact]
    public async Task ApplyHandler_WhenPlaceVerificationFails_Throws422AndDoesNotSave()
    {
        var userId = Guid.NewGuid();
        var trip = Trip.Create(userId, "Delhi to Jaipur", null, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27));
        var uow = new StubUnitOfWork();

        var handler = new ApplyProposedTripEditsCommandHandler(
            new StubTripRepository(trip),
            new StubStopRepo([]),
            new StubAccommodationRepo(),
            new StubChecklistRepo([]),
            new StubPlaceVerifier(returnsVerified: false),
            new StubCurrentUser(userId),
            uow);

        var proposed = new ProposedTripEditsDto(
            TripId: trip.Id,
            Summary: "Add bogus stop",
            StopsToAdd:
            [
                new DraftStopDto(
                    "add-1", 1, 1, "Fake", "Fake", null, TripStopCategory.Checkpoint,
                    new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), null,
                    PlaceResolutionStatus.Resolved,
                    new VerifiedPlaceDto("ChIJ_FORGED", "Fake", "Fake", 0, 0),
                    [])
            ]);

        await Assert.ThrowsAsync<CopilotInvalidOutputException>(() =>
            handler.Handle(new ApplyProposedTripEditsCommand(trip.Id, proposed)));

        Assert.Equal(0, uow.SaveCount);
    }

    [Fact]
    public void ApplyValidator_RejectsFuelCategoryAndUnresolvedStops()
    {
        var tripId = Guid.NewGuid();
        var validator = new ApplyProposedTripEditsCommandValidator();

        var fuelResult = validator.Validate(new ApplyProposedTripEditsCommand(
            tripId,
            new ProposedTripEditsDto(
                tripId,
                "Add fuel",
                NonFuelEstimatesToAdd: [new DraftBudgetEstimateDto(BudgetCategoryType.Fuel, "Fuel", 500m)])));
        Assert.False(fuelResult.IsValid);

        var unresolvedStop = validator.Validate(new ApplyProposedTripEditsCommand(
            tripId,
            new ProposedTripEditsDto(
                tripId,
                "Add unresolved stop",
                StopsToAdd:
                [
                    new DraftStopDto(
                        "s1", 1, 1, "Somewhere", "Somewhere", null, TripStopCategory.Checkpoint,
                        new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), null,
                        PlaceResolutionStatus.Unresolved, null, [])
                ])));
        Assert.False(unresolvedStop.IsValid);
    }

    [Fact]
    public async Task ApplyHandler_InsertsStopAtRequestedPosition_AndSupportsReordering()
    {
        var userId = Guid.NewGuid();
        var trip = Trip.Create(userId, "Delhi to Jaipur", null, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27));
        var delhi = TripStop.Create(
            trip.Id, "Delhi Start", "ChIJ_Delhi", "New Delhi", 28.61, 77.22,
            TripStopCategory.Checkpoint, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), null, 1);
        var jaipur = TripStop.Create(
            trip.Id, "Jaipur Arrival", "ChIJ_Jaipur", "Jaipur, Rajasthan", 26.91, 75.78,
            TripStopCategory.Destination, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27), null, 2);

        var stopRepo = new StubStopRepo([delhi, jaipur]);
        var uow = new StubUnitOfWork();

        var handler = new ApplyProposedTripEditsCommandHandler(
            new StubTripRepository(trip),
            stopRepo,
            new StubAccommodationRepo(),
            new StubChecklistRepo([]),
            new StubPlaceVerifier(returnsVerified: true),
            new StubCurrentUser(userId),
            uow,
            new StubRouteDistanceService(287.44m));

        // 1. Positional insertion: insert Neemrana right after Stop #1 (Delhi), before Jaipur.
        var insertResult = await handler.Handle(new ApplyProposedTripEditsCommand(
            trip.Id,
            new ProposedTripEditsDto(
                trip.Id,
                "Insert Neemrana after Delhi",
                StopsToAdd:
                [
                    new DraftStopDto(
                        "add-neemrana", 1, 1, "Neemrana Breakfast", "Highway King Neemrana", null,
                        TripStopCategory.Food, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), null,
                        PlaceResolutionStatus.Resolved,
                        new VerifiedPlaceDto("ChIJ_Neemrana", "Highway King Neemrana", "NH-48", 27.98, 76.38),
                        [],
                        InsertAfterDisplayOrder: 1)
                ])));

        Assert.Equal(1, insertResult.StopsAddedCount);
        Assert.True(insertResult.RouteChanged);
        Assert.Equal(287.4m, insertResult.UpdatedRouteDistanceKm);
        Assert.Equal(1, delhi.DisplayOrder);
        Assert.Equal(2, stopRepo.AddedStops[0].DisplayOrder);
        Assert.Equal(3, jaipur.DisplayOrder);

        // 2. Reordering existing stops explicitly: move Jaipur before Delhi
        var reorderResult = await handler.Handle(new ApplyProposedTripEditsCommand(
            trip.Id,
            new ProposedTripEditsDto(
                trip.Id,
                "Swap order",
                ReorderedStops:
                [
                    new ProposedStopOrderItemDto(jaipur.Id, "Jaipur Arrival", 1),
                    new ProposedStopOrderItemDto(delhi.Id, "Delhi Start", 2)
                ])));

        Assert.Equal(2, reorderResult.StopsReorderedCount);
        Assert.Equal(1, jaipur.DisplayOrder);
        Assert.Equal(2, delhi.DisplayOrder);
    }

    [Fact]
    public async Task ApplyHandler_UpdatesRemovesStopsBudgetChecklist_AddsAccommodation_AndRejectsFuelRemoval()
    {
        var userId = Guid.NewGuid();
        var trip = Trip.Create(userId, "Delhi to Jaipur", null, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 28));
        trip.InitializeBudget();
        var foodEstimate = trip.Budget!.AddEstimate(BudgetCategoryType.Food, "Snacks", 400m);
        var miscEstimate = trip.Budget.AddEstimate(BudgetCategoryType.Miscellaneous, "Misc Buffer", 500m);
        var fuelEstimate = trip.Budget.AddEstimate(BudgetCategoryType.Fuel, "Fuel", 1200m);
        // BudgetEstimate IDs are EF-generated on insert; assign distinct IDs in this in-memory test.
        SetEntityId(foodEstimate, Guid.NewGuid());
        SetEntityId(miscEstimate, Guid.NewGuid());
        SetEntityId(fuelEstimate, Guid.NewGuid());

        var stop1 = TripStop.Create(
            trip.Id, "Old Stop", "ChIJ_Old", "Old Address", 28.61, 77.22,
            TripStopCategory.Break, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), null, 1);
        var stop2 = TripStop.Create(
            trip.Id, "Jaipur Stay", "ChIJ_Jaipur", "Jaipur, Rajasthan", 26.91, 75.78,
            TripStopCategory.Hotel, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27), null, 2);

        var category = new ChecklistCategory(trip.Id, "Documents", 1);
        var oldItem = category.AddItem("Old Permit", 1, false, false);

        var stopRepo = new StubStopRepo([stop1, stop2]);
        var accRepo = new StubAccommodationRepo();
        var checklistRepo = new StubChecklistRepo([category]);
        var uow = new StubUnitOfWork();

        var handler = new ApplyProposedTripEditsCommandHandler(
            new StubTripRepository(trip),
            stopRepo,
            accRepo,
            checklistRepo,
            new StubPlaceVerifier(returnsVerified: true),
            new StubCurrentUser(userId),
            uow);

        var result = await handler.Handle(new ApplyProposedTripEditsCommand(
            trip.Id,
            new ProposedTripEditsDto(
                trip.Id,
                "Full cleanup and stay",
                StopsToUpdate:
                [
                    new ProposedStopUpdateDto(
                        stop2.Id,
                        "Jaipur Stay",
                        UpdatedName: "Jaipur Heritage Hotel",
                        UpdatedNotes: "Covered parking")
                ],
                StopsToRemove:
                [
                    new ProposedStopRemovalDto(stop1.Id, "Old Stop", "Skipped")
                ],
                BudgetEstimatesToUpdate:
                [
                    new ProposedBudgetEstimateUpdateDto(foodEstimate.Id, BudgetCategoryType.Food, "Snacks", "Meals", 950m)
                ],
                BudgetEstimatesToRemove:
                [
                    new ProposedBudgetEstimateRemovalDto(miscEstimate.Id, BudgetCategoryType.Miscellaneous, "Misc Buffer", 500m)
                ],
                ChecklistItemsToRemove:
                [
                    new ProposedChecklistItemRemovalDto(oldItem.Id, "Documents", "Old Permit")
                ],
                AccommodationsToAdd:
                [
                    new ProposedAccommodationAddDto(
                        stop2.Id,
                        null,
                        "Jaipur Heritage Hotel",
                        AccommodationType.Hotel,
                        new DateOnly(2026, 12, 26),
                        new DateOnly(2026, 12, 27),
                        3200m,
                        "Early check-in")
                ])));

        Assert.Equal(1, result.StopsRemovedCount);
        Assert.Single(stopRepo.RemovedStops);
        Assert.Equal(1, result.StopsUpdatedCount);
        Assert.Equal("Jaipur Heritage Hotel", stop2.Name);
        Assert.Equal("Covered parking", stop2.Notes);
        Assert.Equal(1, stop2.DisplayOrder); // Renumbered after stop1 removed!
        Assert.Equal(1, result.AccommodationsAddedCount);
        Assert.Single(accRepo.AddedAccommodations);
        Assert.Equal(stop2.Id, accRepo.AddedAccommodations[0].TripStopId);
        Assert.Equal(1, result.BudgetEstimatesUpdatedCount);
        Assert.Equal(950m, foodEstimate.EstimatedAmount);
        Assert.Equal(1, result.BudgetEstimatesRemovedCount);
        Assert.DoesNotContain(trip.Budget.Estimates, e => e.Id == miscEstimate.Id);
        Assert.Equal(1, result.ChecklistItemsRemovedCount);
        Assert.Single(checklistRepo.RemovedItems);

        // Validator strictly rejects Fuel updates or removals
        var validator = new ApplyProposedTripEditsCommandValidator();
        var fuelRemovalValidation = validator.Validate(new ApplyProposedTripEditsCommand(
            trip.Id,
            new ProposedTripEditsDto(
                trip.Id,
                "Remove fuel",
                BudgetEstimatesToRemove:
                [
                    new ProposedBudgetEstimateRemovalDto(fuelEstimate.Id, BudgetCategoryType.Fuel, "Fuel", 1200m)
                ])));
        Assert.False(fuelRemovalValidation.IsValid);
    }

    private static void SetEntityId(object entity, Guid id)
    {
        entity.GetType().GetProperty("Id")!.SetValue(entity, id);
    }
}
