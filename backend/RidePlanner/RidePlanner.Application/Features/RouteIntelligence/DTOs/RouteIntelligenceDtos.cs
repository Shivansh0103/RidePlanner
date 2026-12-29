using RidePlanner.Application.Abstractions.RouteIntelligence;

namespace RidePlanner.Application.Features.RouteIntelligence.DTOs;

public enum WeatherHazardCode
{
    Freezing,
    HeavyRain,
    HighWind,
    SnowOrFog
}

public sealed record TripWeatherStopDto(
    Guid StopId,
    string StopName,
    DateOnly Date,
    WeatherDataSource Source,
    double? TempMinC,
    double? TempMaxC,
    int? PrecipitationProbabilityPct,
    double? PrecipitationMm,
    double? MaxWindSpeedKmh,
    int? WeatherCode,
    string? ConditionLabel,
    string? Sunrise,
    string? Sunset,
    int? DaylightMinutes,
    IReadOnlyList<WeatherHazardCode> Hazards,
    string? Message = null);

public sealed record TripWeatherResponse(
    Guid TripId,
    bool IsAvailable,
    IReadOnlyList<TripWeatherStopDto> Items,
    IReadOnlyList<string> Warnings);

public sealed record ElevationPointInput(
    double Latitude,
    double Longitude,
    double? DistanceFromStartKm = null,
    Guid? StopId = null,
    string? Label = null);

public sealed record ElevationPointDto(
    double Latitude,
    double Longitude,
    double DistanceFromStartKm,
    double ElevationMeters,
    double? GradePercent,
    Guid? StopId = null,
    string? Label = null);

public enum AltitudeSeverity
{
    Moderate,
    Extreme
}

public sealed record AltitudeZoneDto(
    double StartDistanceKm,
    double EndDistanceKm,
    double MaxElevationMeters,
    AltitudeSeverity Severity);

public sealed record TripElevationResponse(
    Guid TripId,
    bool IsAvailable,
    double? MinElevationMeters,
    double? MaxElevationMeters,
    double TotalAscentMeters,
    double TotalDescentMeters,
    double MaxGradePercent,
    ElevationPointDto? PeakPoint,
    IReadOnlyList<ElevationPointDto> Points,
    IReadOnlyList<AltitudeZoneDto> HighAltitudeZones,
    string? Message = null);
