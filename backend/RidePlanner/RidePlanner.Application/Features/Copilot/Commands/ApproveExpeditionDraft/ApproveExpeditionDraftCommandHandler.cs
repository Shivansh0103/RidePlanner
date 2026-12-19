using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Trips.Mappings;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;
using RidePlanner.Domain.Services;

namespace RidePlanner.Application.Features.Copilot.Commands.ApproveExpeditionDraft;

public sealed class ApproveExpeditionDraftCommandHandler
    : IRequestHandler<ApproveExpeditionDraftCommand, ApproveExpeditionDraftResult>
{
    private const int MaxConcurrentPlaceVerifications = 4;

    private readonly ICopilotTripPersistence _tripPersistence;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly IRouteDistanceService _routeDistanceService;
    private readonly IUserProfileRepository _userProfileRepository;
    private readonly ICurrentUserService _currentUserService;

    public ApproveExpeditionDraftCommandHandler(
        ICopilotTripPersistence tripPersistence,
        IPlaceResolutionService placeResolutionService,
        IRouteDistanceService routeDistanceService,
        IUserProfileRepository userProfileRepository,
        ICurrentUserService currentUserService)
    {
        _tripPersistence = tripPersistence;
        _placeResolutionService = placeResolutionService;
        _routeDistanceService = routeDistanceService;
        _userProfileRepository = userProfileRepository;
        _currentUserService = currentUserService;
    }

    public async Task<ApproveExpeditionDraftResult> Handle(
        ApproveExpeditionDraftCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        // 1. Idempotency pre-check before doing external Places/Routes verification.
        var existingTrip = await _tripPersistence.FindByIdempotencyKeyAsync(
            currentUserId,
            request.ApprovalRequestId,
            cancellationToken);

        if (existingTrip is not null)
        {
            return new ApproveExpeditionDraftResult(existingTrip.ToResponse(), Created: false);
        }

        // 2. Mandatory approval-time Google Places verification (never trust client-submitted addresses/coords).
        var orderedDraftStops = request.Draft.Stops
            .OrderBy(s => s.Sequence)
            .ThenBy(s => s.ArrivalDate)
            .ToList();

        var verifiedPlaces = await VerifyAllStopsAuthoritativelyAsync(orderedDraftStops, cancellationToken);

        // 3. Recompute authoritative driving route distance from the final verified itinerary.
        var waypoints = verifiedPlaces
            .Select(p => new VerifiedWaypoint(p.PlaceId, p.Latitude, p.Longitude))
            .ToList();

        var routeResult = await _routeDistanceService.ComputeDrivingDistanceKmAsync(waypoints, cancellationToken);

        // 4. Construct authoritative Domain aggregates using RidePlanner domain invariants.
        var trip = Trip.Create(
            currentUserId,
            request.Draft.Metadata.Name.Trim(),
            string.IsNullOrWhiteSpace(request.Draft.Metadata.Description)
                ? null
                : request.Draft.Metadata.Description.Trim(),
            request.Draft.Metadata.StartDate,
            request.Draft.Metadata.EndDate,
            request.ApprovalRequestId);

        var createdStopsByKey = new Dictionary<string, TripStop>(StringComparer.OrdinalIgnoreCase);
        var createdStops = new List<TripStop>(orderedDraftStops.Count);

        for (var i = 0; i < orderedDraftStops.Count; i++)
        {
            var draftStop = orderedDraftStops[i];
            var verified = verifiedPlaces[i];

            var tripStop = TripStop.Create(
                trip.Id,
                draftStop.Name.Trim(),
                verified.PlaceId,
                verified.FormattedAddress,
                verified.Latitude,
                verified.Longitude,
                draftStop.Category,
                draftStop.ArrivalDate,
                draftStop.DepartureDate,
                string.IsNullOrWhiteSpace(draftStop.Notes) ? null : draftStop.Notes.Trim(),
                i + 1);

            createdStops.Add(tripStop);
            createdStopsByKey[draftStop.DraftStopKey.Trim()] = tripStop;
            trip.Stops.Add(tripStop);
        }

        TripStopReconciler.Reconcile(createdStops);

        trip.InitializeBudget();

        if (request.Draft.BudgetAllocations?.TargetBudget is > 0m)
        {
            trip.Budget.UpdateTargetBudget(request.Draft.BudgetAllocations.TargetBudget.Value);
        }

        decimal syncedAccommodationTotal = 0m;
        foreach (var draftAcc in request.Draft.Accommodations ?? [])
        {
            var linkedStop = createdStopsByKey[draftAcc.LinkedDraftStopKey.Trim()];
            var accommodation = Accommodation.Create(
                trip.Id,
                linkedStop.Id,
                draftAcc.Type,
                draftAcc.CheckInDate,
                draftAcc.CheckOutDate,
                checkInTime: null,
                checkOutTime: null,
                confirmationNumber: null,
                contactName: null,
                contactPhone: null,
                website: null,
                bookingNotes: string.IsNullOrWhiteSpace(draftAcc.BookingNotes) ? null : draftAcc.BookingNotes.Trim(),
                cost: draftAcc.EstimatedCost);

            trip.Accommodations.Add(accommodation);

            if (draftAcc.EstimatedCost > 0m)
            {
                syncedAccommodationTotal += draftAcc.EstimatedCost;
                trip.Budget.SyncAccommodationEstimate(
                    accommodation.Id,
                    draftAcc.Name.Trim(),
                    draftAcc.EstimatedCost);
            }
        }

        decimal nonFuelAccommodationTotal = 0m;
        foreach (var estimate in request.Draft.BudgetAllocations?.NonFuelEstimates ?? [])
        {
            if (estimate.Category == BudgetCategoryType.Accommodation)
            {
                nonFuelAccommodationTotal += estimate.EstimatedAmount;
                continue;
            }

            trip.Budget.AddEstimate(
                estimate.Category,
                estimate.Name.Trim(),
                estimate.EstimatedAmount);
        }

        // Prevent double-counting lodging estimates synced from Accommodations while preserving extra buffer.
        if (syncedAccommodationTotal == 0m)
        {
            foreach (var estimate in (request.Draft.BudgetAllocations?.NonFuelEstimates ?? [])
                .Where(e => e.Category == BudgetCategoryType.Accommodation))
            {
                trip.Budget.AddEstimate(
                    BudgetCategoryType.Accommodation,
                    estimate.Name.Trim(),
                    estimate.EstimatedAmount);
            }
        }
        else if (nonFuelAccommodationTotal > syncedAccommodationTotal)
        {
            trip.Budget.AddEstimate(
                BudgetCategoryType.Accommodation,
                "Additional Lodging Buffer",
                nonFuelAccommodationTotal - syncedAccommodationTotal);
        }

        // Deterministic fuel calculation owned by RidePlanner (never trusts client fuel numbers).
        var profile = await _userProfileRepository.GetByUserIdAsync(currentUserId, cancellationToken);
        var mileage = request.Draft.FuelContext?.VehicleMileageKmPerLitre ?? profile?.DefaultFuelEfficiencyKmPerLitre;
        var fuelPrice = request.Draft.FuelContext?.FuelPricePerLitre;

        if (routeResult.IsAvailable &&
            routeResult.DistanceKm is > 0m &&
            mileage is > 0m &&
            fuelPrice is > 0m)
        {
            trip.Budget.CalculateFuelEstimate(
                routeResult.DistanceKm.Value,
                mileage.Value,
                fuelPrice.Value);
        }

        trip.InitializeDefaultChecklist();
        foreach (var category in request.Draft.Checklist?.Categories ?? [])
        {
            if (string.IsNullOrWhiteSpace(category.Name) || category.Items is null || category.Items.Count == 0)
            {
                continue;
            }

            trip.MergeChecklistCategory(
                category.Name,
                category.Items.Select(i => (i.Title, i.IsRequired)));
        }

        // 5. Persist atomically with race-safe unique-constraint fallback.
        var persistResult = await _tripPersistence.PersistApprovedTripAsync(trip, cancellationToken);
        return new ApproveExpeditionDraftResult(persistResult.Trip.ToResponse(), persistResult.Created);
    }

    private async Task<List<VerifiedPlaceResult>> VerifyAllStopsAuthoritativelyAsync(
        IReadOnlyList<DraftStopDto> stops,
        CancellationToken cancellationToken)
    {
        using var semaphore = new SemaphoreSlim(MaxConcurrentPlaceVerifications);
        var errors = new Dictionary<string, string[]>();
        var results = new VerifiedPlaceResult?[stops.Count];

        var tasks = stops.Select(async (stop, index) =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                VerifiedPlaceResult? verified = null;

                if (!string.IsNullOrWhiteSpace(stop.ResolvedPlace?.PlaceId))
                {
                    verified = await _placeResolutionService.VerifyPlaceByIdAsync(
                        stop.ResolvedPlace.PlaceId,
                        cancellationToken);
                }
                else if (!string.IsNullOrWhiteSpace(stop.SearchQuery))
                {
                    var outcome = await _placeResolutionService.ResolvePlaceAsync(
                        stop.SearchQuery,
                        stop.ApproximateLocation,
                        cancellationToken);

                    if (outcome.Status == PlaceResolutionStatus.Resolved)
                    {
                        verified = outcome.ResolvedPlace;
                    }
                }

                results[index] = verified;
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        for (var i = 0; i < stops.Count; i++)
        {
            if (results[i] is null)
            {
                errors[$"stops[{i}]"] =
                [
                    $"Stop '{stops[i].Name}' could not be verified with Google Places. Please select a verified location before approving."
                ];
            }
        }

        if (errors.Count > 0)
        {
            throw new CopilotInvalidOutputException(
                "One or more stops could not be verified against Google Places.",
                errors);
        }

        return results.Select(r => r!).ToList();
    }
}
