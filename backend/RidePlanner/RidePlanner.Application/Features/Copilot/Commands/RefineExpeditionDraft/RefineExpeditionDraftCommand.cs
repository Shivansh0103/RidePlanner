using MediatR;
using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.Commands.RefineExpeditionDraft;

public sealed record RefineExpeditionDraftCommand(
    ExpeditionDraftDto CurrentDraft,
    string Instruction) : IRequest<ExpeditionDraftDto>;
