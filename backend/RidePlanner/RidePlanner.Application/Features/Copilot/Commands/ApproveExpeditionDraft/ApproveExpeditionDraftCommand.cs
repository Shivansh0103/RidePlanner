using MediatR;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Trips.DTOs;

namespace RidePlanner.Application.Features.Copilot.Commands.ApproveExpeditionDraft;

public sealed record ApproveExpeditionDraftCommand(
    Guid ApprovalRequestId,
    ExpeditionDraftDto Draft) : IRequest<ApproveExpeditionDraftResult>;

public sealed record ApproveExpeditionDraftResult(
    TripResponse Trip,
    bool Created);
