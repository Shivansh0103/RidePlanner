using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.DTOs;

public sealed record ProposedTripMetadataEditDto(
    string? UpdatedName = null,
    string? UpdatedDescription = null,
    DateOnly? UpdatedStartDate = null,
    DateOnly? UpdatedEndDate = null);

public sealed record ProposedChecklistItemDto(
    string CategoryName,
    string Title,
    bool IsRequired = true);

public sealed record ProposedStopOrderItemDto(
    Guid StopId,
    string Name,
    int NewDisplayOrder);

public sealed record ProposedStopUpdateDto(
    Guid StopId,
    string OriginalName,
    string? UpdatedName = null,
    TripStopCategory? UpdatedCategory = null,
    DateOnly? UpdatedArrivalDate = null,
    DateOnly? UpdatedDepartureDate = null,
    string? UpdatedNotes = null,
    string? NewLocationQuery = null,
    PlaceResolutionStatus ResolutionStatus = PlaceResolutionStatus.Resolved,
    VerifiedPlaceDto? ResolvedPlace = null,
    IReadOnlyList<VerifiedPlaceDto>? CandidatePlaces = null);

public sealed record ProposedStopRemovalDto(
    Guid StopId,
    string Name,
    string? Reason = null,
    bool HasLinkedAccommodation = false,
    string? LinkedAccommodationSummary = null);

public sealed record ProposedBudgetEstimateUpdateDto(
    Guid EstimateId,
    BudgetCategoryType Category,
    string OriginalName,
    string? UpdatedName = null,
    decimal? UpdatedAmount = null);

public sealed record ProposedBudgetEstimateRemovalDto(
    Guid EstimateId,
    BudgetCategoryType Category,
    string Name,
    decimal EstimatedAmount);

public sealed record ProposedChecklistItemRemovalDto(
    Guid ItemId,
    string CategoryName,
    string Title);

public sealed record ProposedAccommodationAddDto(
    Guid? TripStopId,
    string? LinkedDraftStopKey,
    string TargetStopName,
    AccommodationType Type,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal EstimatedCost,
    string? BookingNotes = null);

public sealed record ProposedTripEditsDto(
    Guid TripId,
    string Summary,
    ProposedTripMetadataEditDto? MetadataUpdate = null,
    IReadOnlyList<DraftStopDto>? StopsToAdd = null,
    IReadOnlyList<DraftBudgetEstimateDto>? NonFuelEstimatesToAdd = null,
    IReadOnlyList<ProposedChecklistItemDto>? ChecklistItemsToAdd = null,
    IReadOnlyList<ProposedStopOrderItemDto>? ReorderedStops = null,
    IReadOnlyList<ProposedStopUpdateDto>? StopsToUpdate = null,
    IReadOnlyList<ProposedStopRemovalDto>? StopsToRemove = null,
    IReadOnlyList<ProposedBudgetEstimateUpdateDto>? BudgetEstimatesToUpdate = null,
    IReadOnlyList<ProposedBudgetEstimateRemovalDto>? BudgetEstimatesToRemove = null,
    IReadOnlyList<ProposedChecklistItemRemovalDto>? ChecklistItemsToRemove = null,
    IReadOnlyList<ProposedAccommodationAddDto>? AccommodationsToAdd = null);

public sealed record ApplyProposedTripEditsRequest(
    ProposedTripEditsDto ProposedEdits);

public sealed record ApplyProposedTripEditsResponse(
    Guid TripId,
    bool MetadataUpdated,
    int StopsAddedCount,
    int BudgetEstimatesAddedCount,
    int ChecklistItemsAddedCount,
    int StopsReorderedCount = 0,
    int StopsUpdatedCount = 0,
    int StopsRemovedCount = 0,
    int BudgetEstimatesUpdatedCount = 0,
    int BudgetEstimatesRemovedCount = 0,
    int ChecklistItemsRemovedCount = 0,
    int AccommodationsAddedCount = 0,
    bool RouteChanged = false,
    decimal? UpdatedRouteDistanceKm = null);
