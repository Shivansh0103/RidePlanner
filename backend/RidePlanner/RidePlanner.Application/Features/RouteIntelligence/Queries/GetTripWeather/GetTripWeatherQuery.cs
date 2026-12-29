using MediatR;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripWeather;

public sealed record GetTripWeatherQuery(Guid TripId) : IRequest<TripWeatherResponse?>;
