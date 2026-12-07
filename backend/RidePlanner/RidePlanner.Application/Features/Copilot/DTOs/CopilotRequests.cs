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

public sealed record CopilotStatusResponse(
    bool Enabled);
