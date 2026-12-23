using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Provider-agnostic contract for generating and refining structured expedition drafts
/// from natural-language rider intent. Implementations live in Infrastructure.
/// </summary>
public interface IExpeditionDraftGenerator
{
    Task<AiDraftGenerationResult> GenerateAsync(
        AiDraftGenerationRequest request,
        CancellationToken cancellationToken = default);

    Task<AiDraftGenerationResult> RefineAsync(
        AiDraftRefinementRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record AiDraftGenerationRequest(
    string Prompt,
    DateOnly? PreferredStartDate,
    decimal? TargetBudget,
    string PreferredCurrencyCode,
    DistanceUnit PreferredDistanceUnit,
    string? DefaultVehicleName,
    decimal? DefaultFuelEfficiencyKmPerLitre);

public sealed record AiDraftRefinementRequest(
    AiRawExpeditionDraft CurrentDraft,
    string Instruction,
    string PreferredCurrencyCode,
    DistanceUnit PreferredDistanceUnit,
    string? DefaultVehicleName,
    decimal? DefaultFuelEfficiencyKmPerLitre);

public sealed record AiDraftGenerationResult(
    AiRawExpeditionDraft Draft,
    string ProviderName,
    string ModelName,
    int RetryCount,
    bool SchemaCorrectionAttempted,
    int? InputTokens,
    int? OutputTokens);

/// <summary>
/// Intent-only AI proposal payload. Structurally omits PlaceIds, coordinates,
/// formatted addresses, route distances, and fuel cost estimates so RidePlanner
/// retains sole ownership of location and financial truth.
/// </summary>
public sealed record AiRawExpeditionDraft(
    AiRawMetadata Metadata,
    IReadOnlyList<AiRawStop> Stops,
    IReadOnlyList<AiRawAccommodation> Accommodations,
    AiRawBudgetAllocations BudgetAllocations,
    AiRawChecklist Checklist);

public sealed record AiRawMetadata(
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    string? TravelStyle);

public sealed record AiRawStop(
    string DraftStopKey,
    int Sequence,
    int DayNumber,
    string Name,
    string SearchQuery,
    string? ApproximateLocation,
    TripStopCategory Category,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    string? Notes);

public sealed record AiRawAccommodation(
    string DraftAccommodationKey,
    string LinkedDraftStopKey,
    string Name,
    AccommodationType Type,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal EstimatedCost,
    string? BookingNotes);

public sealed record AiRawBudgetAllocations(
    decimal? TargetBudget,
    IReadOnlyList<AiRawBudgetEstimate> NonFuelEstimates);

public sealed record AiRawBudgetEstimate(
    BudgetCategoryType Category,
    string Name,
    decimal EstimatedAmount);

public sealed record AiRawChecklist(
    IReadOnlyList<AiRawChecklistCategory> Categories);

public sealed record AiRawChecklistCategory(
    string Name,
    IReadOnlyList<AiRawChecklistItem> Items);

public sealed record AiRawChecklistItem(
    string Title,
    bool IsRequired);
