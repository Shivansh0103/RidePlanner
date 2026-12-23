using MediatR;
using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.Commands.DiscussExpeditionPlan;

public sealed record DiscussExpeditionPlanCommand(
    string Message,
    IReadOnlyList<CopilotChatTurnDto>? History = null,
    ExpeditionDraftDto? CurrentDraft = null,
    string? CurrentPrompt = null,
    Guid? TripId = null) : IRequest<DiscussExpeditionResponse>;
