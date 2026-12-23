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

public sealed record ProposedTripEditsDto(
    Guid TripId,
    string Summary,
    ProposedTripMetadataEditDto? MetadataUpdate = null,
    IReadOnlyList<DraftStopDto>? StopsToAdd = null,
    IReadOnlyList<DraftBudgetEstimateDto>? NonFuelEstimatesToAdd = null,
    IReadOnlyList<ProposedChecklistItemDto>? ChecklistItemsToAdd = null,
    IReadOnlyList<ProposedStopOrderItemDto>? ReorderedStops = null);

public sealed record ApplyProposedTripEditsRequest(
    ProposedTripEditsDto ProposedEdits);

public sealed record ApplyProposedTripEditsResponse(
    Guid TripId,
    bool MetadataUpdated,
    int StopsAddedCount,
    int BudgetEstimatesAddedCount,
    int ChecklistItemsAddedCount,
    int StopsReorderedCount = 0);
