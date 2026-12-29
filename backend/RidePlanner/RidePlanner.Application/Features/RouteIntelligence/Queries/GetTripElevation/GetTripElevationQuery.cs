using MediatR;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripElevation;

public sealed record GetTripElevationQuery(
    Guid TripId,
    IReadOnlyList<ElevationPointInput>? PathPoints = null) : IRequest<TripElevationResponse?>;
