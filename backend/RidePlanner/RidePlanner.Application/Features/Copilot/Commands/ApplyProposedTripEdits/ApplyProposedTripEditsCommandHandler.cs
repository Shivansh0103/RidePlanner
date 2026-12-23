using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Entities.Checklist;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;

public sealed class ApplyProposedTripEditsCommandHandler
    : IRequestHandler<ApplyProposedTripEditsCommand, ApplyProposedTripEditsResponse>
{
    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IChecklistRepository _checklistRepository;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public ApplyProposedTripEditsCommandHandler(
        ITripRepository tripRepository,
        ITripStopRepository tripStopRepository,
        IChecklistRepository checklistRepository,
        IPlaceResolutionService placeResolutionService,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _tripRepository = tripRepository;
        _tripStopRepository = tripStopRepository;
        _checklistRepository = checklistRepository;
        _placeResolutionService = placeResolutionService;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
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

        // 2. Reorder existing stops and/or insert verified new stops cleanly at requested positions
        var stopsAddedCount = 0;
        var stopsReorderedCount = 0;
        var stopsToAdd = edits.StopsToAdd ?? [];
        var reorderedStops = edits.ReorderedStops ?? [];

        if (stopsToAdd.Count > 0 || reorderedStops.Count > 0)
        {
            var existingStops = (await _tripStopRepository.GetByTripIdAsync(trip.Id, cancellationToken))
                .OrderBy(s => s.DisplayOrder)
                .ToList();

            if (existingStops.Count + stopsToAdd.Count > CopilotContractConstraints.MaxStops)
            {
                throw new DomainException($"Total trip stops cannot exceed {CopilotContractConstraints.MaxStops}.");
            }

            var existingById = existingStops.ToDictionary(s => s.Id);
            var originalOrderById = existingStops.ToDictionary(s => s.Id, s => s.DisplayOrder);

            var workingOrder = new List<TripStop>(existingStops);

            if (reorderedStops.Count > 0)
            {
                var seenIds = new HashSet<Guid>();
                var reorderedList = new List<TripStop>();
                foreach (var item in reorderedStops.OrderBy(r => r.NewDisplayOrder))
                {
                    if (!existingById.TryGetValue(item.StopId, out var matchedStop))
                    {
                        throw new DomainException($"Stop '{item.StopId}' does not belong to this trip.");
                    }

                    if (seenIds.Add(item.StopId))
                    {
                        reorderedList.Add(matchedStop);
                    }
                }

                // Append any existing stops omitted from ReorderedStops in their relative order.
                foreach (var remaining in existingStops)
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
        }

        // 3. Add non-fuel budget estimates cleanly (never fuel)
        var budgetEstimatesAddedCount = 0;
        var estimatesToAdd = edits.NonFuelEstimatesToAdd ?? [];
        if (estimatesToAdd.Count > 0)
        {
            trip.InitializeBudget();
            foreach (var estimate in estimatesToAdd)
            {
                trip.Budget!.AddEstimate(
                    estimate.Category,
                    estimate.Name.Trim(),
                    Math.Round(estimate.EstimatedAmount, 2, MidpointRounding.AwayFromZero));
                budgetEstimatesAddedCount++;
            }
        }

        // 4. Add checklist items without duplicating existing items
        var checklistItemsAddedCount = 0;
        var checklistItemsToAdd = edits.ChecklistItemsToAdd ?? [];
        if (checklistItemsToAdd.Count > 0)
        {
            var existingCategories = await _checklistRepository.GetCategoriesByTripIdAsync(trip.Id, cancellationToken);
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

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new ApplyProposedTripEditsResponse(
            trip.Id,
            metadataUpdated,
            stopsAddedCount,
            budgetEstimatesAddedCount,
            checklistItemsAddedCount,
            stopsReorderedCount);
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
