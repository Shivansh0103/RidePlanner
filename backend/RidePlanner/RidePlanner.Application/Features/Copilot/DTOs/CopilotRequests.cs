using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.DTOs;

public sealed record GenerateExpeditionDraftRequest(
    string Prompt,
    DateOnly? PreferredStartDate = null,
    decimal? TargetBudget = null,
    decimal? VehicleMileageKmPerLitre = null,
    decimal? FuelPricePerLitre = null);

public sealed record RefineExpeditionDraftRequest(
    ExpeditionDraftDto CurrentDraft,
    string Instruction);

public sealed record ApproveExpeditionDraftRequest(
    Guid ApprovalRequestId,
    ExpeditionDraftDto Draft);

public sealed record CopilotChatTurnDto(
    string Role,
    string Content);

public sealed record DiscussExpeditionRequest(
    string Message,
    IReadOnlyList<CopilotChatTurnDto>? History = null,
    ExpeditionDraftDto? CurrentDraft = null,
    string? CurrentPrompt = null,
    Guid? TripId = null);

public sealed record DiscussExpeditionResponse(
    string Reply,
    string? SuggestedAction = null,
    string? SuggestedActionKind = null,
    ProposedTripEditsDto? ProposedEdits = null);

public sealed record CopilotStatusResponse(
    bool Enabled);
