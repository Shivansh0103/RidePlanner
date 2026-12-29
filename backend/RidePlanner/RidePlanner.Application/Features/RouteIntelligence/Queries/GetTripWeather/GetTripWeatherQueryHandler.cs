using MediatR;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Abstractions.RouteIntelligence;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;
using RidePlanner.Application.Features.RouteIntelligence.Services;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripWeather;

public sealed class GetTripWeatherQueryHandler : IRequestHandler<GetTripWeatherQuery, TripWeatherResponse?>
{
    private const int MaxStopsForWeather = 25;

    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _stopRepository;
    private readonly IWeatherService _weatherService;
    private readonly ICurrentUserService _currentUserService;

    public GetTripWeatherQueryHandler(
        ITripRepository tripRepository,
        ITripStopRepository stopRepository,
        IWeatherService weatherService,
        ICurrentUserService currentUserService)
    {
        _tripRepository = tripRepository;
        _stopRepository = stopRepository;
        _weatherService = weatherService;
        _currentUserService = currentUserService;
    }

    public async Task<TripWeatherResponse?> Handle(
        GetTripWeatherQuery request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var trip = await _tripRepository.GetByIdAsync(request.TripId, currentUserId, cancellationToken);
        if (trip is null)
        {
            return null;
        }

        var stops = await _stopRepository.GetByTripIdAsync(request.TripId, cancellationToken);
        var validStops = stops
            .Where(s => s.Latitude.HasValue && s.Longitude.HasValue &&
                        (s.Latitude.Value != 0 || s.Longitude.Value != 0))
            .OrderBy(s => s.DisplayOrder)
            .Take(MaxStopsForWeather)
            .ToList();

        if (validStops.Count == 0)
        {
            return new TripWeatherResponse(
                request.TripId,
                false,
                [],
                ["Add at least one stop with coordinates to load weather intelligence."]);
        }

        var requests = validStops
            .Select(s => new WeatherStopRequest(
                s.Id,
                s.Name,
                s.Latitude!.Value,
                s.Longitude!.Value,
                s.ArrivalDate,
                s.DepartureDate))
            .ToList();

        var result = await _weatherService.GetTripWeatherAsync(requests, cancellationToken);
        var stopNameById = validStops.ToDictionary(s => s.Id, s => s.Name);

        var items = result.Days
            .Select(day => new TripWeatherStopDto(
                day.StopId,
                stopNameById.GetValueOrDefault(day.StopId, "Stop"),
                day.Date,
                day.Source,
                day.TempMinC,
                day.TempMaxC,
                day.PrecipitationProbabilityPct,
                day.PrecipitationMm,
                day.MaxWindSpeedKmh,
                day.WeatherCode,
                WeatherHazardClassifier.GetConditionLabel(day.WeatherCode),
                day.SunriseIso,
                day.SunsetIso,
                WeatherHazardClassifier.CalculateDaylightMinutes(day.SunriseIso, day.SunsetIso),
                WeatherHazardClassifier.Classify(
                    day.TempMinC,
                    day.PrecipitationProbabilityPct,
                    day.PrecipitationMm,
                    day.MaxWindSpeedKmh,
                    day.WeatherCode),
                day.Message))
            .ToList();

        return new TripWeatherResponse(
            request.TripId,
            result.IsAvailable,
            items,
            result.Warnings);
    }
}
