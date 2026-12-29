using MediatR;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;
using RidePlanner.Application.Features.RouteIntelligence.Services;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripElevation;

public sealed class GetTripElevationQueryHandler : IRequestHandler<GetTripElevationQuery, TripElevationResponse?>
{
    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _stopRepository;
    private readonly IElevationService _elevationService;
    private readonly ICurrentUserService _currentUserService;

    public GetTripElevationQueryHandler(
        ITripRepository tripRepository,
        ITripStopRepository stopRepository,
        IElevationService elevationService,
        ICurrentUserService currentUserService)
    {
        _tripRepository = tripRepository;
        _stopRepository = stopRepository;
        _elevationService = elevationService;
        _currentUserService = currentUserService;
    }

    public async Task<TripElevationResponse?> Handle(
        GetTripElevationQuery request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var trip = await _tripRepository.GetByIdAsync(request.TripId, currentUserId, cancellationToken);
        if (trip is null)
        {
            return null;
        }

        IReadOnlyList<ElevationSamplePoint> samplePoints;
        if (request.PathPoints is { Count: > 0 })
        {
            samplePoints = request.PathPoints
                .Select(p => new ElevationSamplePoint(
                    p.Latitude,
                    p.Longitude,
                    p.DistanceFromStartKm,
                    p.StopId,
                    p.Label))
                .ToList();
        }
        else
        {
            var stops = await _stopRepository.GetByTripIdAsync(request.TripId, cancellationToken);
            samplePoints = stops
                .Where(s => s.Latitude.HasValue && s.Longitude.HasValue &&
                            (s.Latitude.Value != 0 || s.Longitude.Value != 0))
                .OrderBy(s => s.DisplayOrder)
                .Take(GetTripElevationQueryValidator.MaxPathPoints)
                .Select(s => new ElevationSamplePoint(
                    s.Latitude!.Value,
                    s.Longitude!.Value,
                    null,
                    s.Id,
                    s.Name))
                .ToList();
        }

        if (samplePoints.Count == 0)
        {
            return new TripElevationResponse(
                request.TripId,
                false,
                null,
                null,
                0,
                0,
                0,
                null,
                [],
                [],
                "Add at least one stop with coordinates to load elevation data.");
        }

        var elevationResult = await _elevationService.GetElevationsMetersAsync(samplePoints, cancellationToken);
        if (!elevationResult.IsAvailable)
        {
            return new TripElevationResponse(
                request.TripId,
                false,
                null,
                null,
                0,
                0,
                0,
                null,
                [],
                [],
                elevationResult.Message ?? "Elevation data is temporarily unavailable.");
        }

        return ElevationProfileCalculator.BuildProfile(
            request.TripId,
            samplePoints,
            elevationResult.ElevationsMeters);
    }
}
