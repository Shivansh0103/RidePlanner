using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.DiscussExpeditionPlan;

public sealed class DiscussExpeditionPlanCommandHandler
    : IRequestHandler<DiscussExpeditionPlanCommand, DiscussExpeditionResponse>
{
    private readonly IExpeditionPlanAdvisor _planAdvisor;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly IUserProfileRepository _userProfileRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IAccommodationRepository _accommodationRepository;
    private readonly IChecklistRepository _checklistRepository;

    public DiscussExpeditionPlanCommandHandler(
        IExpeditionPlanAdvisor planAdvisor,
        IPlaceResolutionService placeResolutionService,
        IUserProfileRepository userProfileRepository,
        ICurrentUserService currentUserService,
        ITripRepository tripRepository,
        ITripStopRepository tripStopRepository,
        IAccommodationRepository accommodationRepository,
        IChecklistRepository checklistRepository)
    {
        _planAdvisor = planAdvisor;
        _placeResolutionService = placeResolutionService;
        _userProfileRepository = userProfileRepository;
        _currentUserService = currentUserService;
        _tripRepository = tripRepository;
        _tripStopRepository = tripStopRepository;
        _accommodationRepository = accommodationRepository;
        _checklistRepository = checklistRepository;
    }

    public async Task<DiscussExpeditionResponse> Handle(
        DiscussExpeditionPlanCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var profile = await _userProfileRepository.GetByUserIdAsync(currentUserId, cancellationToken);
        var currencyCode = profile?.PreferredCurrencyCode ?? "INR";
        var distanceUnit = profile?.DistanceUnit ?? DistanceUnit.Kilometers;

        AiPersistedTripContext? persistedTrip = null;
        if (request.TripId.HasValue && request.TripId.Value != Guid.Empty)
        {
            persistedTrip = await LoadPersistedTripContextAsync(
                request.TripId.Value,
                currentUserId,
                cancellationToken);
        }

        var normalizedHistory = (request.History ?? [])
            .Select(t => new AiChatTurn(
                string.Equals(t.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                t.Content.Trim()))
            .ToList();

        var result = await _planAdvisor.DiscussAsync(
            new AiPlanDiscussionRequest(
                Message: request.Message.Trim(),
                History: normalizedHistory,
                CurrentDraft: request.CurrentDraft,
                CurrentPrompt: string.IsNullOrWhiteSpace(request.CurrentPrompt) ? null : request.CurrentPrompt.Trim(),
                PreferredCurrencyCode: currencyCode,
                PreferredDistanceUnit: distanceUnit,
                DefaultVehicleName: profile?.DefaultVehicleName,
                DefaultFuelEfficiencyKmPerLitre: profile?.DefaultFuelEfficiencyKmPerLitre,
                PersistedTrip: persistedTrip),
            cancellationToken);

        ProposedTripEditsDto? proposedEdits = null;
        if (persistedTrip is not null && result.RawProposedEdits is not null)
        {
            proposedEdits = await BuildProposedEditsDtoAsync(
                persistedTrip,
                result.RawProposedEdits,
                cancellationToken);
        }

        return new DiscussExpeditionResponse(
            result.Reply,
            result.SuggestedAction,
            result.SuggestedActionKind,
            proposedEdits);
    }

    private async Task<ProposedTripEditsDto?> BuildProposedEditsDtoAsync(
        AiPersistedTripContext persistedTrip,
        AiRawProposedTripEdits rawEdits,
        CancellationToken cancellationToken)
    {
        var effectiveStart = rawEdits.MetadataUpdate?.UpdatedStartDate ?? persistedTrip.StartDate;
        var effectiveEnd = rawEdits.MetadataUpdate?.UpdatedEndDate ?? persistedTrip.EndDate;
        if (effectiveEnd < effectiveStart)
        {
            effectiveEnd = effectiveStart;
        }

        if (effectiveEnd.DayNumber - effectiveStart.DayNumber + 1 > CopilotContractConstraints.MaxTripDurationDays)
        {
            effectiveEnd = effectiveStart.AddDays(CopilotContractConstraints.MaxTripDurationDays - 1);
        }

        ProposedTripMetadataEditDto? metadataUpdate = null;
        if (rawEdits.MetadataUpdate is not null)
        {
            var newName = string.IsNullOrWhiteSpace(rawEdits.MetadataUpdate.UpdatedName) ||
                          rawEdits.MetadataUpdate.UpdatedName.Trim().Length < CopilotContractConstraints.MinTripNameLength
                ? null
                : Truncate(rawEdits.MetadataUpdate.UpdatedName.Trim(), CopilotContractConstraints.MaxTripNameLength);
            var newDesc = string.IsNullOrWhiteSpace(rawEdits.MetadataUpdate.UpdatedDescription)
                ? null
                : Truncate(rawEdits.MetadataUpdate.UpdatedDescription.Trim(), CopilotContractConstraints.MaxTripDescriptionLength);
            var newStart = rawEdits.MetadataUpdate.UpdatedStartDate;
            var newEnd = rawEdits.MetadataUpdate.UpdatedEndDate.HasValue ? effectiveEnd : (DateOnly?)null;

            if (newName is not null || newDesc is not null || newStart.HasValue || newEnd.HasValue)
            {
                metadataUpdate = new ProposedTripMetadataEditDto(newName, newDesc, newStart, newEnd);
            }
        }

        IReadOnlyList<DraftStopDto> resolvedStopsToAdd = [];
        if (rawEdits.StopsToAdd.Count > 0)
        {
            var rawAdditions = rawEdits.StopsToAdd.Take(5).ToList();
            var rawStops = rawAdditions
                .Select((s, idx) => new AiRawStop(
                    DraftStopKey: s.DraftStopKey,
                    Sequence: idx + 1,
                    DayNumber: s.DayNumber,
                    Name: s.Name,
                    SearchQuery: s.SearchQuery,
                    ApproximateLocation: s.ApproximateLocation,
                    Category: s.Category,
                    ArrivalDate: s.ArrivalDate,
                    DepartureDate: s.DepartureDate,
                    Notes: s.Notes))
                .ToList();

            var insertOrderByKey = rawAdditions.ToDictionary(
                s => s.DraftStopKey.Trim(),
                s => s.InsertAfterDisplayOrder,
                StringComparer.Ordinal);

            var resolved = await CopilotDraftEnricher.ResolveStopsAsync(
                rawStops,
                effectiveStart,
                effectiveEnd,
                previousStopsByKey: null,
                _placeResolutionService,
                cancellationToken);

            resolvedStopsToAdd = resolved
                .Select(s => s with
                {
                    InsertAfterDisplayOrder = insertOrderByKey.TryGetValue(s.DraftStopKey, out var order)
                        ? order
                        : null
                })
                .ToList();
        }

        var existingStopsById = persistedTrip.Stops.ToDictionary(s => s.Id);
        var reorderedStops = (rawEdits.ReorderedStops ?? [])
            .Where(r => existingStopsById.ContainsKey(r.StopId))
            .GroupBy(r => r.StopId)
            .Select(g => g.First())
            .OrderBy(r => r.NewDisplayOrder)
            .Select((r, idx) => new ProposedStopOrderItemDto(
                r.StopId,
                existingStopsById[r.StopId].Name,
                idx + 1))
            .ToList();

        var estimates = rawEdits.NonFuelEstimatesToAdd
            .Where(e => e.Category != BudgetCategoryType.Fuel &&
                        Enum.IsDefined(e.Category) &&
                        !string.IsNullOrWhiteSpace(e.Name) &&
                        e.EstimatedAmount >= 0m)
            .Take(5)
            .Select(e => new DraftBudgetEstimateDto(
                e.Category,
                Truncate(e.Name.Trim(), CopilotContractConstraints.MaxEstimateNameLength),
                Math.Round(e.EstimatedAmount, 2, MidpointRounding.AwayFromZero)))
            .ToList();

        var checklist = rawEdits.ChecklistItemsToAdd
            .Where(c => !string.IsNullOrWhiteSpace(c.CategoryName) && !string.IsNullOrWhiteSpace(c.Title))
            .Take(10)
            .Select(c => new ProposedChecklistItemDto(
                Truncate(c.CategoryName.Trim(), CopilotContractConstraints.MaxChecklistCategoryNameLength),
                Truncate(c.Title.Trim(), CopilotContractConstraints.MaxChecklistItemTitleLength),
                c.IsRequired))
            .ToList();

        // Update existing stops (resolve new place ONLY if relocating via NewLocationQuery)
        var stopsToUpdate = new List<ProposedStopUpdateDto>();
        if (rawEdits.StopsToUpdate is { Count: > 0 })
        {
            var seenUpdateIds = new HashSet<Guid>();
            foreach (var rawUpd in rawEdits.StopsToUpdate.Take(10))
            {
                if (!existingStopsById.TryGetValue(rawUpd.StopId, out var existingStop) || !seenUpdateIds.Add(rawUpd.StopId))
                {
                    continue;
                }

                var updatedName = string.IsNullOrWhiteSpace(rawUpd.UpdatedName)
                    ? null
                    : Truncate(rawUpd.UpdatedName.Trim(), CopilotContractConstraints.MaxStopNameLength);
                var updatedNotes = rawUpd.UpdatedNotes is null
                    ? null
                    : Truncate(rawUpd.UpdatedNotes.Trim(), CopilotContractConstraints.MaxStopNotesLength);
                var updatedArr = rawUpd.UpdatedArrivalDate.HasValue
                    ? (rawUpd.UpdatedArrivalDate.Value < effectiveStart ? effectiveStart : rawUpd.UpdatedArrivalDate.Value > effectiveEnd ? effectiveEnd : rawUpd.UpdatedArrivalDate.Value)
                    : (DateOnly?)null;
                var updatedDep = rawUpd.UpdatedDepartureDate.HasValue
                    ? (rawUpd.UpdatedDepartureDate.Value < effectiveStart ? effectiveStart : rawUpd.UpdatedDepartureDate.Value > effectiveEnd ? effectiveEnd : rawUpd.UpdatedDepartureDate.Value)
                    : (DateOnly?)null;

                var locationQuery = string.IsNullOrWhiteSpace(rawUpd.NewLocationQuery)
                    ? null
                    : rawUpd.NewLocationQuery.Trim();

                PlaceResolutionStatus resStatus = PlaceResolutionStatus.Resolved;
                VerifiedPlaceDto? resolvedPlace = null;
                IReadOnlyList<VerifiedPlaceDto>? candidatePlaces = null;

                if (locationQuery is not null)
                {
                    var resolution = await _placeResolutionService.ResolvePlaceAsync(
                        locationQuery,
                        rawUpd.ApproximateLocation,
                        cancellationToken);
                    resStatus = resolution.Status;
                    resolvedPlace = resolution.ResolvedPlace is null
                        ? null
                        : new VerifiedPlaceDto(
                            resolution.ResolvedPlace.PlaceId,
                            resolution.ResolvedPlace.DisplayName,
                            resolution.ResolvedPlace.FormattedAddress,
                            resolution.ResolvedPlace.Latitude,
                            resolution.ResolvedPlace.Longitude);
                    candidatePlaces = resolution.Candidates
                        .Select(c => new VerifiedPlaceDto(
                            c.PlaceId,
                            c.DisplayName,
                            c.FormattedAddress,
                            c.Latitude,
                            c.Longitude))
                        .ToList();
                }

                stopsToUpdate.Add(new ProposedStopUpdateDto(
                    StopId: existingStop.Id,
                    OriginalName: existingStop.Name,
                    UpdatedName: updatedName,
                    UpdatedCategory: rawUpd.UpdatedCategory,
                    UpdatedArrivalDate: updatedArr,
                    UpdatedDepartureDate: updatedDep,
                    UpdatedNotes: updatedNotes,
                    NewLocationQuery: locationQuery,
                    ResolutionStatus: resStatus,
                    ResolvedPlace: resolvedPlace,
                    CandidatePlaces: candidatePlaces));
            }
        }

        // Remove existing stops (flag linked accommodations so UI displays destructive warning)
        var removedStopIds = new HashSet<Guid>();
        var stopsToRemove = (rawEdits.StopsToRemove ?? [])
            .Where(r => existingStopsById.ContainsKey(r.StopId) && removedStopIds.Add(r.StopId))
            .Take(10)
            .Select(r =>
            {
                var stop = existingStopsById[r.StopId];
                return new ProposedStopRemovalDto(
                    StopId: stop.Id,
                    Name: stop.Name,
                    Reason: string.IsNullOrWhiteSpace(r.Reason) ? null : Truncate(r.Reason.Trim(), 200),
                    HasLinkedAccommodation: stop.HasAccommodation,
                    LinkedAccommodationSummary: stop.AccommodationSummary);
            })
            .ToList();

        // Filter out updates/reorders targeting a stop that is already being removed in the same proposal
        if (removedStopIds.Count > 0)
        {
            stopsToUpdate = stopsToUpdate.Where(u => !removedStopIds.Contains(u.StopId)).ToList();
            reorderedStops = reorderedStops.Where(r => !removedStopIds.Contains(r.StopId)).ToList();
        }

        // Budget estimate updates/removals (non-fuel only, must belong to this trip)
        var existingEstimatesById = (persistedTrip.Budget?.NonFuelEstimates ?? [])
            .Where(e => e.Category != BudgetCategoryType.Fuel)
            .ToDictionary(e => e.Id);

        var budgetEstimatesToRemove = (rawEdits.BudgetEstimatesToRemove ?? [])
            .Where(b => existingEstimatesById.ContainsKey(b.EstimateId))
            .GroupBy(b => b.EstimateId)
            .Select(g => g.First())
            .Take(10)
            .Select(b =>
            {
                var existing = existingEstimatesById[b.EstimateId];
                return new ProposedBudgetEstimateRemovalDto(
                    existing.Id,
                    existing.Category,
                    existing.Name,
                    existing.EstimatedAmount);
            })
            .ToList();

        var removedEstimateIds = budgetEstimatesToRemove.Select(b => b.EstimateId).ToHashSet();
        var budgetEstimatesToUpdate = (rawEdits.BudgetEstimatesToUpdate ?? [])
            .Where(b => existingEstimatesById.ContainsKey(b.EstimateId) && !removedEstimateIds.Contains(b.EstimateId))
            .GroupBy(b => b.EstimateId)
            .Select(g => g.First())
            .Take(10)
            .Select(b =>
            {
                var existing = existingEstimatesById[b.EstimateId];
                return new ProposedBudgetEstimateUpdateDto(
                    existing.Id,
                    existing.Category,
                    existing.Name,
                    string.IsNullOrWhiteSpace(b.UpdatedName)
                        ? null
                        : Truncate(b.UpdatedName.Trim(), CopilotContractConstraints.MaxEstimateNameLength),
                    b.UpdatedAmount.HasValue
                        ? Math.Round(b.UpdatedAmount.Value, 2, MidpointRounding.AwayFromZero)
                        : null);
            })
            .Where(b => b.UpdatedName is not null || b.UpdatedAmount.HasValue)
            .ToList();

        // Checklist item removals (must belong to this trip)
        var existingItemsById = (persistedTrip.Checklist.Items ?? [])
            .ToDictionary(i => i.Id);

        var checklistItemsToRemove = (rawEdits.ChecklistItemsToRemove ?? [])
            .Where(c => existingItemsById.ContainsKey(c.ItemId))
            .GroupBy(c => c.ItemId)
            .Select(g => g.First())
            .Take(20)
            .Select(c =>
            {
                var item = existingItemsById[c.ItemId];
                return new ProposedChecklistItemRemovalDto(
                    item.Id,
                    item.CategoryName,
                    item.Title);
            })
            .ToList();

        // Accommodations to add (must target an existing stop without a stay OR a draft key in StopsToAdd)
        var addedStopsByKey = resolvedStopsToAdd.ToDictionary(s => s.DraftStopKey, StringComparer.Ordinal);
        var accommodationsToAdd = new List<ProposedAccommodationAddDto>();
        if (rawEdits.AccommodationsToAdd is { Count: > 0 })
        {
            var seenAccTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawAcc in rawEdits.AccommodationsToAdd.Take(5))
            {
                string? targetName = null;
                Guid? tripStopId = null;
                string? linkedKey = null;

                if (rawAcc.TripStopId.HasValue &&
                    existingStopsById.TryGetValue(rawAcc.TripStopId.Value, out var targetStop) &&
                    !targetStop.HasAccommodation &&
                    !removedStopIds.Contains(targetStop.Id))
                {
                    tripStopId = targetStop.Id;
                    targetName = targetStop.Name;
                }
                else if (!string.IsNullOrWhiteSpace(rawAcc.LinkedDraftStopKey) &&
                         addedStopsByKey.TryGetValue(rawAcc.LinkedDraftStopKey.Trim(), out var newStop))
                {
                    linkedKey = newStop.DraftStopKey;
                    targetName = newStop.Name;
                }

                if (targetName is null)
                {
                    continue;
                }

                var dedupKey = tripStopId.HasValue ? $"id:{tripStopId}" : $"key:{linkedKey}";
                if (!seenAccTargets.Add(dedupKey))
                {
                    continue;
                }

                var ci = rawAcc.CheckInDate < effectiveStart ? effectiveStart : rawAcc.CheckInDate;
                var co = rawAcc.CheckOutDate <= ci ? ci.AddDays(1) : rawAcc.CheckOutDate;
                accommodationsToAdd.Add(new ProposedAccommodationAddDto(
                    TripStopId: tripStopId,
                    LinkedDraftStopKey: linkedKey,
                    TargetStopName: targetName,
                    Type: rawAcc.Type,
                    CheckInDate: ci,
                    CheckOutDate: co,
                    EstimatedCost: Math.Round(rawAcc.EstimatedCost, 2, MidpointRounding.AwayFromZero),
                    BookingNotes: string.IsNullOrWhiteSpace(rawAcc.BookingNotes) ? null : Truncate(rawAcc.BookingNotes.Trim(), 500)));
            }
        }

        if (metadataUpdate is null &&
            resolvedStopsToAdd.Count == 0 &&
            estimates.Count == 0 &&
            checklist.Count == 0 &&
            reorderedStops.Count == 0 &&
            stopsToUpdate.Count == 0 &&
            stopsToRemove.Count == 0 &&
            budgetEstimatesToUpdate.Count == 0 &&
            budgetEstimatesToRemove.Count == 0 &&
            checklistItemsToRemove.Count == 0 &&
            accommodationsToAdd.Count == 0)
        {
            return null;
        }

        return new ProposedTripEditsDto(
            TripId: persistedTrip.TripId,
            Summary: Truncate(rawEdits.Summary.Trim(), 200),
            MetadataUpdate: metadataUpdate,
            StopsToAdd: resolvedStopsToAdd,
            NonFuelEstimatesToAdd: estimates,
            ChecklistItemsToAdd: checklist,
            ReorderedStops: reorderedStops.Count > 0 ? reorderedStops : null,
            StopsToUpdate: stopsToUpdate.Count > 0 ? stopsToUpdate : null,
            StopsToRemove: stopsToRemove.Count > 0 ? stopsToRemove : null,
            BudgetEstimatesToUpdate: budgetEstimatesToUpdate.Count > 0 ? budgetEstimatesToUpdate : null,
            BudgetEstimatesToRemove: budgetEstimatesToRemove.Count > 0 ? budgetEstimatesToRemove : null,
            ChecklistItemsToRemove: checklistItemsToRemove.Count > 0 ? checklistItemsToRemove : null,
            AccommodationsToAdd: accommodationsToAdd.Count > 0 ? accommodationsToAdd : null);
    }

    private async Task<AiPersistedTripContext> LoadPersistedTripContextAsync(
        Guid tripId,
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        var trip = await _tripRepository.GetWithBudgetAsync(tripId, ownerUserId, cancellationToken)
            ?? throw new NotFoundException("Trip", tripId);

        var stops = await _tripStopRepository.GetByTripIdAsync(tripId, cancellationToken);
        var accommodations = await _accommodationRepository.GetByTripIdAsync(tripId, cancellationToken);
        var categories = await _checklistRepository.GetCategoriesByTripIdAsync(tripId, cancellationToken);

        var accommodationsByStopId = accommodations
            .GroupBy(a => a.TripStopId)
            .ToDictionary(g => g.Key, g => g.First());

        var stopContexts = stops
            .OrderBy(s => s.DisplayOrder)
            .Select(s =>
            {
                var hasStay = accommodationsByStopId.TryGetValue(s.Id, out var acc);
                return new AiPersistedTripStopContext(
                    s.Id,
                    s.DisplayOrder,
                    s.Name,
                    s.Category,
                    s.ArrivalDate,
                    s.DepartureDate,
                    s.FormattedAddress,
                    HasAccommodation: hasStay,
                    AccommodationSummary: hasStay ? $"{acc!.Type} ({acc.CheckInDate:yyyy-MM-dd} to {acc.CheckOutDate:yyyy-MM-dd})" : null);
            })
            .ToList();

        var stopNamesById = stops.ToDictionary(s => s.Id, s => s.Name);
        var accommodationNames = accommodations
            .Select(a =>
            {
                var placeName = a.TripStop?.Name
                    ?? (stopNamesById.TryGetValue(a.TripStopId, out var name) ? name : "Stop");
                return $"{placeName} ({a.Type})";
            })
            .ToList();

        var budgetContext = trip.Budget is null
            ? null
            : new AiPersistedTripBudgetContext(
                trip.Budget.TargetBudget,
                trip.Budget.EstimatedCost,
                trip.Budget.ActualCost,
                trip.Budget.Estimates
                    .Where(e => e.Category != BudgetCategoryType.Fuel)
                    .Select(e => new AiPersistedBudgetEstimateContext(
                        e.Id,
                        e.Category,
                        e.Title,
                        e.EstimatedAmount))
                    .ToList());

        var allItemContexts = categories
            .SelectMany(c => c.Items.Select(i => new AiPersistedChecklistItemContext(
                i.Id,
                c.Name,
                i.Title,
                i.IsCompleted,
                i.IsRequired)))
            .ToList();

        var checklistContext = new AiPersistedTripChecklistContext(
            TotalItems: allItemContexts.Count,
            CompletedItems: allItemContexts.Count(i => i.IsCompleted),
            RequiredRemainingItems: allItemContexts.Count(i => i.IsRequired && !i.IsCompleted),
            Items: allItemContexts);

        return new AiPersistedTripContext(
            trip.Id,
            trip.Name,
            trip.Status,
            trip.StartDate,
            trip.EndDate,
            trip.Description,
            stopContexts,
            accommodationNames,
            budgetContext,
            checklistContext);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
