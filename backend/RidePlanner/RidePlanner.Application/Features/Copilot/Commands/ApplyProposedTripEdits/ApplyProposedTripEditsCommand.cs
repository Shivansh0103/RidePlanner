using MediatR;
using RidePlanner.Application.Features.Copilot.DTOs;

namespace RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;

public sealed record ApplyProposedTripEditsCommand(
    Guid TripId,
    ProposedTripEditsDto ProposedEdits) : IRequest<ApplyProposedTripEditsResponse>;
