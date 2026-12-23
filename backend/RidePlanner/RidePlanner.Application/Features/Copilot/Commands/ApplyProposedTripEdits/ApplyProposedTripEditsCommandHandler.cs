using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Entities.Checklist;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;

public sealed class ApplyProposedTripEditsCommandHandler
    : IRequestHandler<ApplyProposedTripEditsCommand, ApplyProposedTripEditsResponse>
{
    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IAccommodationRepository _accommodationRepository;
    private readonly IChecklistRepository _checklistRepository;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRouteDistanceService? _routeDistanceService;

    public ApplyProposedTripEditsCommandHandler(
        ITripRepository tripRepository,
        ITripStopRepository tripStopRepository,
        IAccommodationRepository accommodationRepository,
        IChecklistRepository checklistRepository,
        IPlaceResolutionService placeResolutionService,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IRouteDistanceService? routeDistanceService = null)
    {
        _tripRepository = tripRepository;
        _tripStopRepository = tripStopRepository;
        _accommodationRepository = accommodationRepository;
        _checklistRepository = checklistRepository;
        _placeResolutionService = placeResolutionService;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _routeDistanceService = routeDistanceService;
    }

    public async Task<ApplyProposedTripEditsResponse> Handle(
        ApplyProposedTripEditsCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var trip = await _tripRepository.GetWithBudgetAsync(request.TripId, currentUserId, cancellationToken)
            ?? throw new NotFoundException("Trip", request.TripId);

        var edits = request.ProposedEdits;

        // 1. Optional metadata updates
        var metadataUpdated = false;
        if (edits.MetadataUpdate is not null)
        {
            var newName = !string.IsNullOrWhiteSpace(edits.MetadataUpdate.UpdatedName)
                ? edits.MetadataUpdate.UpdatedName.Trim()
                : trip.Name;
            var newDesc = edits.MetadataUpdate.UpdatedDescription is not null
                ? (string.IsNullOrWhiteSpace(edits.MetadataUpdate.UpdatedDescription) ? null : edits.MetadataUpdate.UpdatedDescription.Trim())
                : trip.Description;
            var newStart = edits.MetadataUpdate.UpdatedStartDate ?? trip.StartDate;
            var newEnd = edits.MetadataUpdate.UpdatedEndDate ?? trip.EndDate;

            if (newEnd < newStart)
            {
                throw new DomainException("Updated end date cannot be before start date.");
            }

            if (newEnd.DayNumber - newStart.DayNumber + 1 > CopilotContractConstraints.MaxTripDurationDays)
            {
                throw new DomainException($"Trip duration cannot exceed {CopilotContractConstraints.MaxTripDurationDays} days.");
            }

            if (!string.Equals(newName, trip.Name, StringComparison.Ordinal) ||
                !string.Equals(newDesc, trip.Description, StringComparison.Ordinal) ||
                newStart != trip.StartDate ||
                newEnd != trip.EndDate)
            {
                trip.Update(newName, newDesc, newStart, newEnd);
                metadataUpdated = true;
            }
        }

        // 2. Stop removals, updates, reordering, and verified additions
        var stopsAddedCount = 0;
        var stopsReorderedCount = 0;
        var stopsUpdatedCount = 0;
        var stopsRemovedCount = 0;
        var stopRelocated = false;
        var finalOrderedStops = new List<TripStop>();
        var stopsToAdd = edits.StopsToAdd ?? [];
        var stopsToUpdate = edits.StopsToUpdate ?? [];
        var stopsToRemove = edits.StopsToRemove ?? [];
        var reorderedStops = edits.ReorderedStops ?? [];
        var accommodationsToAdd = edits.AccommodationsToAdd ?? [];
        var newStopIdByDraftKey = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var removedStopIds = new HashSet<Guid>();

        if (stopsToAdd.Count > 0 || stopsToUpdate.Count > 0 || stopsToRemove.Count > 0 || reorderedStops.Count > 0)
        {
            var existingStops = (await _tripStopRepository.GetByTripIdAsync(trip.Id, cancellationToken))
                .OrderBy(s => s.DisplayOrder)
                .ToList();

            var existingById = existingStops.ToDictionary(s => s.Id);
            var originalOrderById = existingStops.ToDictionary(s => s.Id, s => s.DisplayOrder);

            // 2a. Remove stops first (EF cascade deletes linked accommodation if present)
            foreach (var removal in stopsToRemove)
            {
                if (!existingById.TryGetValue(removal.StopId, out var stopToDelete))
                {
                    throw new DomainException($"Stop '{removal.StopId}' does not belong to this trip.");
                }

                if (removedStopIds.Add(removal.StopId))
                {
                    _tripStopRepository.Remove(stopToDelete);
                    stopsRemovedCount++;
                }
            }

            var survivingStops = existingStops.Where(s => !removedStopIds.Contains(s.Id)).ToList();
            if (survivingStops.Count + stopsToAdd.Count > CopilotContractConstraints.MaxStops)
            {
                throw new DomainException($"Total trip stops cannot exceed {CopilotContractConstraints.MaxStops}.");
            }

            // 2b. Update existing stops (re-verifying place with Google Places whenever relocating)
            foreach (var upd in stopsToUpdate)
            {
                if (removedStopIds.Contains(upd.StopId))
                {
                    continue;
                }

                if (!existingById.TryGetValue(upd.StopId, out var stop))
                {
                    throw new DomainException($"Stop '{upd.StopId}' does not belong to this trip.");
                }

                var newPlaceId = stop.PlaceId;
                var newAddress = stop.FormattedAddress;
                var newLat = stop.Latitude;
                var newLng = stop.Longitude;

                if (!string.IsNullOrWhiteSpace(upd.NewLocationQuery))
                {
                    var placeId = upd.ResolvedPlace?.PlaceId?.Trim();
                    if (string.IsNullOrWhiteSpace(placeId))
                    {
                        throw new CopilotInvalidOutputException(
                            $"Stop '{stop.Name}' relocation is missing an authoritative Google PlaceId.");
                    }

                    var verified = await _placeResolutionService.VerifyPlaceByIdAsync(placeId, cancellationToken)
                        ?? throw new CopilotInvalidOutputException(
                            $"Stop '{stop.Name}' relocated destination could not be verified with Google Places.");

                    newPlaceId = verified.PlaceId;
                    newAddress = verified.FormattedAddress;
                    newLat = verified.Latitude;
                    newLng = verified.Longitude;
                    stopRelocated = true;
                }

                var newName = !string.IsNullOrWhiteSpace(upd.UpdatedName) ? upd.UpdatedName.Trim() : stop.Name;
                var newCategory = upd.UpdatedCategory ?? stop.Category;
                var newArrival = ClampDate(upd.UpdatedArrivalDate ?? stop.ArrivalDate, trip.StartDate, trip.EndDate);
                var rawDep = upd.UpdatedDepartureDate ?? stop.DepartureDate;
                var newDeparture = ClampDate(rawDep < newArrival ? newArrival : rawDep, trip.StartDate, trip.EndDate);
                var newNotes = upd.UpdatedNotes is not null
                    ? (string.IsNullOrWhiteSpace(upd.UpdatedNotes) ? null : upd.UpdatedNotes.Trim())
                    : stop.Notes;

                stop.Update(
                    newName,
                    newPlaceId,
                    newAddress,
                    newLat,
                    newLng,
                    newCategory,
                    newArrival,
                    newDeparture,
                    newNotes,
                    stop.DisplayOrder);
                stopsUpdatedCount++;
            }

            var workingOrder = new List<TripStop>(survivingStops);

            if (reorderedStops.Count > 0)
            {
                var seenIds = new HashSet<Guid>();
                var reorderedList = new List<TripStop>();
                foreach (var item in reorderedStops.OrderBy(r => r.NewDisplayOrder))
                {
                    if (removedStopIds.Contains(item.StopId))
                    {
                        continue;
                    }

                    if (!existingById.TryGetValue(item.StopId, out var matchedStop))
                    {
                        throw new DomainException($"Stop '{item.StopId}' does not belong to this trip.");
                    }

                    if (seenIds.Add(item.StopId))
                    {
                        reorderedList.Add(matchedStop);
                    }
                }

                // Append any surviving existing stops omitted from ReorderedStops in their relative order.
                foreach (var remaining in survivingStops)
                {
                    if (seenIds.Add(remaining.Id))
                    {
                        reorderedList.Add(remaining);
                    }
                }

                workingOrder = reorderedList;
            }

            if (stopsToAdd.Count > 0)
            {
                var verifiedByKey = new Dictionary<string, VerifiedPlaceResult>(StringComparer.Ordinal);
                var verificationErrors = new List<string>();

                foreach (var proposedStop in stopsToAdd)
                {
                    var placeId = proposedStop.ResolvedPlace?.PlaceId?.Trim();
                    if (string.IsNullOrWhiteSpace(placeId))
                    {
                        verificationErrors.Add($"Stop '{proposedStop.Name}' is missing an authoritative Google PlaceId.");
                        continue;
                    }

                    var verified = await _placeResolutionService.VerifyPlaceByIdAsync(placeId, cancellationToken);
                    if (verified is null)
                    {
                        verificationErrors.Add($"Stop '{proposedStop.Name}' could not be verified with Google Places.");
                        continue;
                    }

                    verifiedByKey[proposedStop.DraftStopKey] = verified;
                }

                if (verificationErrors.Count > 0)
                {
                    throw new CopilotInvalidOutputException(
                        "One or more proposed stop locations could not be verified with Google Places.",
                        new Dictionary<string, string[]> { ["stopsToAdd"] = verificationErrors.ToArray() });
                }

                // Track how many new stops have been inserted at each anchor so multiple additions stay ordered.
                var anchorShift = new Dictionary<int, int>();

                foreach (var proposedStop in stopsToAdd.OrderBy(s => s.Sequence))
                {
                    var verified = verifiedByKey[proposedStop.DraftStopKey];
                    var arrival = ClampDate(proposedStop.ArrivalDate, trip.StartDate, trip.EndDate);
                    var departure = ClampDate(
                        proposedStop.DepartureDate < arrival ? arrival : proposedStop.DepartureDate,
                        trip.StartDate,
                        trip.EndDate);

                    var insertIndex = ResolveStopInsertIndex(
                        workingOrder,
                        originalOrderById,
                        proposedStop.InsertAfterDisplayOrder,
                        arrival,
                        anchorShift);

                    var stopEntity = TripStop.Create(
                        tripId: trip.Id,
                        name: string.IsNullOrWhiteSpace(proposedStop.Name) ? verified.DisplayName : proposedStop.Name.Trim(),
                        placeId: verified.PlaceId,
                        formattedAddress: verified.FormattedAddress,
                        latitude: verified.Latitude,
                        longitude: verified.Longitude,
                        category: proposedStop.Category,
                        arrivalDate: arrival,
                        departureDate: departure,
                        notes: string.IsNullOrWhiteSpace(proposedStop.Notes) ? null : proposedStop.Notes.Trim(),
                        displayOrder: insertIndex + 1);

                    workingOrder.Insert(insertIndex, stopEntity);
                    _tripStopRepository.Add(stopEntity);
                    newStopIdByDraftKey[proposedStop.DraftStopKey] = stopEntity.Id;
                    stopsAddedCount++;
                }
            }

            for (var i = 0; i < workingOrder.Count; i++)
            {
                var targetOrder = i + 1;
                var stop = workingOrder[i];
                if (originalOrderById.TryGetValue(stop.Id, out var prevOrder) && prevOrder != targetOrder)
                {
                    stopsReorderedCount++;
                }

                stop.SetDisplayOrder(targetOrder);
            }

            finalOrderedStops = workingOrder;
        }

        // 2c. Add accommodations linked to existing or newly created stops
        var accommodationsAddedCount = 0;
        if (accommodationsToAdd.Count > 0)
        {
            var existingAccommodations = await _accommodationRepository.GetByTripIdAsync(trip.Id, cancellationToken);
            var occupiedStopIds = existingAccommodations
                .Where(a => !removedStopIds.Contains(a.TripStopId))
                .Select(a => a.TripStopId)
                .ToHashSet();

            var validExistingStops = (await _tripStopRepository.GetByTripIdAsync(trip.Id, cancellationToken))
                .Where(s => !removedStopIds.Contains(s.Id))
                .Select(s => s.Id)
                .ToHashSet();

            foreach (var acc in accommodationsToAdd)
            {
                Guid? resolvedStopId = null;
                if (acc.TripStopId.HasValue && validExistingStops.Contains(acc.TripStopId.Value))
                {
                    resolvedStopId = acc.TripStopId.Value;
                }
                else if (!string.IsNullOrWhiteSpace(acc.LinkedDraftStopKey) &&
                         newStopIdByDraftKey.TryGetValue(acc.LinkedDraftStopKey, out var newStopId))
                {
                    resolvedStopId = newStopId;
                }

                if (!resolvedStopId.HasValue || occupiedStopIds.Contains(resolvedStopId.Value))
                {
                    continue;
                }

                var checkIn = ClampDate(acc.CheckInDate, trip.StartDate, trip.EndDate);
                var checkOut = acc.CheckOutDate > checkIn ? acc.CheckOutDate : checkIn.AddDays(1);
                if (checkOut > trip.EndDate && trip.EndDate > checkIn)
                {
                    checkOut = trip.EndDate;
                }

                var accommodation = Accommodation.Create(
                    tripId: trip.Id,
                    tripStopId: resolvedStopId.Value,
                    type: acc.Type,
                    checkInDate: checkIn,
                    checkOutDate: checkOut,
                    checkInTime: null,
                    checkOutTime: null,
                    confirmationNumber: null,
                    contactName: null,
                    contactPhone: null,
                    website: null,
                    bookingNotes: string.IsNullOrWhiteSpace(acc.BookingNotes) ? null : acc.BookingNotes.Trim(),
                    cost: Math.Round(acc.EstimatedCost, 2, MidpointRounding.AwayFromZero));

                _accommodationRepository.Add(accommodation);
                occupiedStopIds.Add(resolvedStopId.Value);
                accommodationsAddedCount++;
            }
        }

        // 3. Budget estimates: add, update, and remove non-fuel estimates cleanly (never Fuel)
        var budgetEstimatesAddedCount = 0;
        var budgetEstimatesUpdatedCount = 0;
        var budgetEstimatesRemovedCount = 0;
        var estimatesToAdd = edits.NonFuelEstimatesToAdd ?? [];
        var estimatesToUpdate = edits.BudgetEstimatesToUpdate ?? [];
        var estimatesToRemove = edits.BudgetEstimatesToRemove ?? [];

        if (estimatesToAdd.Count > 0 || estimatesToUpdate.Count > 0 || estimatesToRemove.Count > 0)
        {
            trip.InitializeBudget();

            foreach (var removal in estimatesToRemove)
            {
                var existing = trip.Budget!.Estimates.FirstOrDefault(e => e.Id == removal.EstimateId);
                if (existing is null)
                {
                    continue;
                }

                if (existing.Category == BudgetCategoryType.Fuel)
                {
                    throw new DomainException("Fuel estimates are owned by RidePlanner's Fuel Calculator and cannot be removed via Copilot edits.");
                }

                if (trip.Budget.RemoveEstimate(existing.Id))
                {
                    budgetEstimatesRemovedCount++;
                }
            }

            foreach (var upd in estimatesToUpdate)
            {
                var existing = trip.Budget!.Estimates.FirstOrDefault(e => e.Id == upd.EstimateId);
                if (existing is null)
                {
                    continue;
                }

                if (existing.Category == BudgetCategoryType.Fuel)
                {
                    throw new DomainException("Fuel estimates are owned by RidePlanner's Fuel Calculator and cannot be modified via Copilot edits.");
                }

                var updatedName = !string.IsNullOrWhiteSpace(upd.UpdatedName) ? upd.UpdatedName.Trim() : existing.Title;
                var updatedAmount = upd.UpdatedAmount.HasValue
                    ? Math.Round(upd.UpdatedAmount.Value, 2, MidpointRounding.AwayFromZero)
                    : existing.EstimatedAmount;

                if (trip.Budget.UpdateEstimate(existing.Id, updatedName, updatedAmount))
                {
                    budgetEstimatesUpdatedCount++;
                }
            }

            foreach (var estimate in estimatesToAdd)
            {
                trip.Budget!.AddEstimate(
                    estimate.Category,
                    estimate.Name.Trim(),
                    Math.Round(estimate.EstimatedAmount, 2, MidpointRounding.AwayFromZero));
                budgetEstimatesAddedCount++;
            }
        }

        // 4. Checklist items: add (without duplicates) and remove existing
        var checklistItemsAddedCount = 0;
        var checklistItemsRemovedCount = 0;
        var checklistItemsToAdd = edits.ChecklistItemsToAdd ?? [];
        var checklistItemsToRemove = edits.ChecklistItemsToRemove ?? [];

        if (checklistItemsToAdd.Count > 0 || checklistItemsToRemove.Count > 0)
        {
            var existingCategories = await _checklistRepository.GetCategoriesByTripIdAsync(trip.Id, cancellationToken);
            var ownedCategoryIds = existingCategories.Select(c => c.Id).ToHashSet();

            foreach (var removal in checklistItemsToRemove)
            {
                var item = await _checklistRepository.GetItemByIdAsync(removal.ItemId, cancellationToken);
                if (item is not null && ownedCategoryIds.Contains(item.CategoryId))
                {
                    _checklistRepository.RemoveItem(item);
                    checklistItemsRemovedCount++;
                }
            }

            if (checklistItemsToAdd.Count > 0)
            {
                var existingCategoryMap = existingCategories.ToDictionary(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase);
                var nextCategoryOrder = existingCategories.Count > 0
                    ? existingCategories.Max(c => c.DisplayOrder) + 1
                    : 1;

                foreach (var group in checklistItemsToAdd.GroupBy(i => i.CategoryName.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    if (existingCategoryMap.TryGetValue(group.Key, out var existingCategory))
                    {
                        var existingTitles = existingCategory.Items
                            .Select(i => i.Title.Trim())
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var nextItemOrder = existingCategory.Items.Count > 0
                            ? existingCategory.Items.Max(i => i.DisplayOrder) + 1
                            : 1;

                        foreach (var item in group)
                        {
                            var title = item.Title.Trim();
                            if (existingTitles.Add(title))
                            {
                                _checklistRepository.AddItem(new ChecklistItem(
                                    existingCategory.Id,
                                    title,
                                    nextItemOrder++,
                                    isCompleted: false,
                                    isRequired: item.IsRequired));
                                checklistItemsAddedCount++;
                            }
                        }
                    }
                    else
                    {
                        var newCategory = new ChecklistCategory(trip.Id, group.Key, nextCategoryOrder++);
                        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var itemOrder = 1;

                        foreach (var item in group)
                        {
                            var title = item.Title.Trim();
                            if (seenTitles.Add(title))
                            {
                                newCategory.AddItem(title, itemOrder++, isCompleted: false, isRequired: item.IsRequired);
                                checklistItemsAddedCount++;
                            }
                        }

                        _checklistRepository.AddCategory(newCategory);
                    }
                }
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var routeChanged = stopsAddedCount > 0 || stopsReorderedCount > 0 || stopsRemovedCount > 0 || stopRelocated;
        decimal? updatedRouteDistanceKm = null;

        if (routeChanged && _routeDistanceService is not null)
        {
            var waypoints = finalOrderedStops
                .Where(s => !string.IsNullOrWhiteSpace(s.PlaceId) && s.Latitude.HasValue && s.Longitude.HasValue)
                .Select(s => new VerifiedWaypoint(s.PlaceId!, s.Latitude!.Value, s.Longitude!.Value))
                .ToList();

            if (waypoints.Count >= 2)
            {
                try
                {
                    var routeResult = await _routeDistanceService.ComputeDrivingDistanceKmAsync(waypoints, cancellationToken);
                    if (routeResult.IsAvailable && routeResult.DistanceKm.HasValue && routeResult.DistanceKm.Value > 0m)
                    {
                        updatedRouteDistanceKm = Math.Round(routeResult.DistanceKm.Value, 1, MidpointRounding.AwayFromZero);
                    }
                }
                catch
                {
                    // Route distance lookup is advisory post-commit; never fail approved stop edits.
                }
            }
        }

        return new ApplyProposedTripEditsResponse(
            trip.Id,
            metadataUpdated,
            stopsAddedCount,
            budgetEstimatesAddedCount,
            checklistItemsAddedCount,
            stopsReorderedCount,
            stopsUpdatedCount,
            stopsRemovedCount,
            budgetEstimatesUpdatedCount,
            budgetEstimatesRemovedCount,
            checklistItemsRemovedCount,
            accommodationsAddedCount,
            routeChanged,
            updatedRouteDistanceKm);
    }

    private static int ResolveStopInsertIndex(
        List<TripStop> workingOrder,
        Dictionary<Guid, int> originalOrderById,
        int? insertAfterDisplayOrder,
        DateOnly arrivalDate,
        Dictionary<int, int> anchorShift)
    {
        if (insertAfterDisplayOrder.HasValue)
        {
            var anchor = Math.Max(0, insertAfterDisplayOrder.Value);
            var shift = anchorShift.TryGetValue(anchor, out var count) ? count : 0;
            anchorShift[anchor] = shift + 1;

            if (anchor == 0)
            {
                return Math.Min(shift, workingOrder.Count);
            }

            for (var i = workingOrder.Count - 1; i >= 0; i--)
            {
                if (originalOrderById.TryGetValue(workingOrder[i].Id, out var origOrder) && origOrder <= anchor)
                {
                    return Math.Min(i + 1 + shift, workingOrder.Count);
                }
            }

            return workingOrder.Count;
        }

        // Chronological default: place after the last stop whose arrival date <= new stop's arrival date.
        var lastSameOrEarlierIndex = -1;
        for (var i = 0; i < workingOrder.Count; i++)
        {
            if (workingOrder[i].ArrivalDate <= arrivalDate)
            {
                lastSameOrEarlierIndex = i;
            }
        }

        return lastSameOrEarlierIndex >= 0 ? lastSameOrEarlierIndex + 1 : 0;
    }

    private static DateOnly ClampDate(DateOnly value, DateOnly min, DateOnly max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
