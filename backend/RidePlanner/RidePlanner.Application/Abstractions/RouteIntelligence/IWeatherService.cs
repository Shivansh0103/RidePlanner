namespace RidePlanner.Application.Abstractions.RouteIntelligence;

public enum WeatherDataSource
{
    Forecast,
    TypicalConditions,
    Historical,
    Unavailable
}

public sealed record WeatherStopRequest(
    Guid StopId,
    string StopName,
    double Latitude,
    double Longitude,
    DateOnly ArrivalDate,
    DateOnly DepartureDate);

public sealed record WeatherStopDayResult(
    Guid StopId,
    DateOnly Date,
    WeatherDataSource Source,
    double? TempMinC,
    double? TempMaxC,
    int? PrecipitationProbabilityPct,
    double? PrecipitationMm,
    double? MaxWindSpeedKmh,
    int? WeatherCode,
    string? SunriseIso,
    string? SunsetIso,
    string? Message = null);

public sealed record WeatherMatrixResult(
    bool IsAvailable,
    IReadOnlyList<WeatherStopDayResult> Days,
    IReadOnlyList<string> Warnings);

public interface IWeatherService
{
    Task<WeatherMatrixResult> GetTripWeatherAsync(
        IReadOnlyList<WeatherStopRequest> stops,
        CancellationToken cancellationToken = default);
}
