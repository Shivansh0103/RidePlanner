using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.DTOs;

public sealed record ExpeditionDraftDto(
    string SchemaVersion,
    Guid DraftId,
    int Revision,
    DraftMetadataDto Metadata,
    IReadOnlyList<DraftStopDto> Stops,
    IReadOnlyList<DraftAccommodationDto> Accommodations,
    DraftBudgetAllocationsDto BudgetAllocations,
    DraftFuelContextDto FuelContext,
    DraftChecklistDto Checklist,
    DraftResolutionSummaryDto ResolutionStatus,
    IReadOnlyList<DraftWarningDto> Warnings);

public sealed record DraftMetadataDto(
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    string CurrencyCode,
    string? TravelStyle);

public sealed record DraftStopDto(
    string DraftStopKey,
    int Sequence,
    int DayNumber,
    string Name,
    string SearchQuery,
    string? ApproximateLocation,
    TripStopCategory Category,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    string? Notes,
    PlaceResolutionStatus ResolutionStatus,
    VerifiedPlaceDto? ResolvedPlace,
    IReadOnlyList<VerifiedPlaceDto> CandidatePlaces,
    int? InsertAfterDisplayOrder = null);

public sealed record VerifiedPlaceDto(
    string PlaceId,
    string DisplayName,
    string FormattedAddress,
    double Latitude,
    double Longitude);

public sealed record DraftAccommodationDto(
    string DraftAccommodationKey,
    string LinkedDraftStopKey,
    string Name,
    AccommodationType Type,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal EstimatedCost,
    string? BookingNotes);

public sealed record DraftBudgetAllocationsDto(
    decimal? TargetBudget,
    IReadOnlyList<DraftBudgetEstimateDto> NonFuelEstimates);

public sealed record DraftBudgetEstimateDto(
    BudgetCategoryType Category,
    string Name,
    decimal EstimatedAmount);

public enum FuelContextStatus
{
    PendingRoute = 1,
    PendingVehicleProfile = 2,
    Computed = 3
}

public sealed record DraftFuelContextDto(
    FuelContextStatus Status,
    decimal? AuthoritativeRouteDistanceKm,
    decimal? VehicleMileageKmPerLitre,
    decimal? FuelPricePerLitre,
    decimal? EstimatedFuelLitres,
    decimal? EstimatedFuelCost,
    string? Notes);

public sealed record DraftChecklistDto(
    IReadOnlyList<DraftChecklistCategoryDto> Categories);

public sealed record DraftChecklistCategoryDto(
    string Name,
    IReadOnlyList<DraftChecklistItemDto> Items);

public sealed record DraftChecklistItemDto(
    string Title,
    bool IsRequired);

public enum OverallResolutionStatus
{
    Resolved = 1,
    Partial = 2,
    Unresolved = 3
}

public sealed record DraftResolutionSummaryDto(
    OverallResolutionStatus Overall,
    int ResolvedStopCount,
    int AmbiguousStopCount,
    int UnresolvedStopCount);

public sealed record DraftWarningDto(
    string Code,
    string? TargetKey,
    string Message);
