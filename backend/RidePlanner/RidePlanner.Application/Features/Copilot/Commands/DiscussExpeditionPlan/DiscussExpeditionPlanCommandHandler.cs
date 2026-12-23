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

        if (metadataUpdate is null &&
            resolvedStopsToAdd.Count == 0 &&
            estimates.Count == 0 &&
            checklist.Count == 0 &&
            reorderedStops.Count == 0)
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
            ReorderedStops: reorderedStops.Count > 0 ? reorderedStops : null);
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

        var stopContexts = stops
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new AiPersistedTripStopContext(
                s.Id,
                s.DisplayOrder,
                s.Name,
                s.Category,
                s.ArrivalDate,
                s.DepartureDate,
                s.FormattedAddress))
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
                trip.Budget.ActualCost);

        var allItems = categories.SelectMany(c => c.Items).ToList();
        var checklistContext = new AiPersistedTripChecklistContext(
            TotalItems: allItems.Count,
            CompletedItems: allItems.Count(i => i.IsCompleted),
            RequiredRemainingItems: allItems.Count(i => i.IsRequired && !i.IsCompleted));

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
