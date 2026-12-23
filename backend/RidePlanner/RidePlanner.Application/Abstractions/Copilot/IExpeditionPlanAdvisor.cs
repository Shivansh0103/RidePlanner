using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Provider-agnostic advisory chat service that answers rider questions about
/// feasibility, pacing, route stops, or logistics before or during draft review
/// without writing unapproved trips or overriding RidePlanner route/fuel truth.
/// </summary>
public interface IExpeditionPlanAdvisor
{
    Task<AiPlanDiscussionResult> DiscussAsync(
        AiPlanDiscussionRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record AiChatTurn(
    string Role,
    string Content);

public sealed record AiPlanDiscussionRequest(
    string Message,
    IReadOnlyList<AiChatTurn> History,
    ExpeditionDraftDto? CurrentDraft,
    string? CurrentPrompt,
    string PreferredCurrencyCode,
    DistanceUnit PreferredDistanceUnit,
    string? DefaultVehicleName,
    decimal? DefaultFuelEfficiencyKmPerLitre,
    AiPersistedTripContext? PersistedTrip = null);

public sealed record AiPersistedTripContext(
    Guid TripId,
    string Name,
    TripStatus Status,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Description,
    IReadOnlyList<AiPersistedTripStopContext> Stops,
    IReadOnlyList<string> AccommodationNames,
    AiPersistedTripBudgetContext? Budget,
    AiPersistedTripChecklistContext Checklist);

public sealed record AiPersistedTripStopContext(
    Guid Id,
    int DisplayOrder,
    string Name,
    TripStopCategory Category,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    string FormattedAddress,
    bool HasAccommodation = false,
    string? AccommodationSummary = null);

public sealed record AiPersistedBudgetEstimateContext(
    Guid Id,
    BudgetCategoryType Category,
    string Name,
    decimal EstimatedAmount);

public sealed record AiPersistedTripBudgetContext(
    decimal TargetBudget,
    decimal EstimatedCost,
    decimal ActualCost,
    IReadOnlyList<AiPersistedBudgetEstimateContext>? NonFuelEstimates = null);

public sealed record AiPersistedChecklistItemContext(
    Guid Id,
    string CategoryName,
    string Title,
    bool IsCompleted,
    bool IsRequired);

public sealed record AiPersistedTripChecklistContext(
    int TotalItems,
    int CompletedItems,
    int RequiredRemainingItems,
    IReadOnlyList<AiPersistedChecklistItemContext>? Items = null);

public sealed record AiPlanDiscussionResult(
    string Reply,
    string? SuggestedAction,
    string? SuggestedActionKind,
    string ProviderName,
    string ModelName,
    int RetryCount,
    int? InputTokens,
    int? OutputTokens,
    AiRawProposedTripEdits? RawProposedEdits = null);

public sealed record AiRawProposedTripEdits(
    string Summary,
    AiRawTripMetadataEdit? MetadataUpdate,
    IReadOnlyList<AiRawProposedStopAddition> StopsToAdd,
    IReadOnlyList<AiRawBudgetEstimate> NonFuelEstimatesToAdd,
    IReadOnlyList<AiRawProposedChecklistItem> ChecklistItemsToAdd,
    IReadOnlyList<AiRawProposedStopOrderItem>? ReorderedStops = null,
    IReadOnlyList<AiRawProposedStopUpdate>? StopsToUpdate = null,
    IReadOnlyList<AiRawProposedStopRemoval>? StopsToRemove = null,
    IReadOnlyList<AiRawProposedBudgetEstimateUpdate>? BudgetEstimatesToUpdate = null,
    IReadOnlyList<AiRawProposedBudgetEstimateRemoval>? BudgetEstimatesToRemove = null,
    IReadOnlyList<AiRawProposedChecklistItemRemoval>? ChecklistItemsToRemove = null,
    IReadOnlyList<AiRawProposedAccommodationAdd>? AccommodationsToAdd = null);

public sealed record AiRawProposedStopUpdate(
    Guid StopId,
    string? UpdatedName,
    TripStopCategory? UpdatedCategory,
    DateOnly? UpdatedArrivalDate,
    DateOnly? UpdatedDepartureDate,
    string? UpdatedNotes,
    string? NewLocationQuery,
    string? ApproximateLocation);

public sealed record AiRawProposedStopRemoval(
    Guid StopId,
    string? Name,
    string? Reason);

public sealed record AiRawProposedBudgetEstimateUpdate(
    Guid EstimateId,
    string? UpdatedName,
    decimal? UpdatedAmount);

public sealed record AiRawProposedBudgetEstimateRemoval(
    Guid EstimateId,
    string? Name);

public sealed record AiRawProposedChecklistItemRemoval(
    Guid ItemId,
    string? Title);

public sealed record AiRawProposedAccommodationAdd(
    Guid? TripStopId,
    string? LinkedDraftStopKey,
    AccommodationType Type,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal EstimatedCost,
    string? BookingNotes);

public sealed record AiRawProposedStopOrderItem(
    Guid StopId,
    string Name,
    int NewDisplayOrder);

public sealed record AiRawTripMetadataEdit(
    string? UpdatedName,
    string? UpdatedDescription,
    DateOnly? UpdatedStartDate,
    DateOnly? UpdatedEndDate);

public sealed record AiRawProposedStopAddition(
    string DraftStopKey,
    int DayNumber,
    string Name,
    string SearchQuery,
    string? ApproximateLocation,
    TripStopCategory Category,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    string? Notes,
    int? InsertAfterDisplayOrder = null);

public sealed record AiRawProposedChecklistItem(
    string CategoryName,
    string Title,
    bool IsRequired);
