namespace RidePlanner.Application.Abstractions.RouteIntelligence;

public sealed record ElevationSamplePoint(
    double Latitude,
    double Longitude,
    double? DistanceFromStartKm = null,
    Guid? StopId = null,
    string? Label = null);

public sealed record ElevationPointResult(
    double Latitude,
    double Longitude,
    double DistanceFromStartKm,
    double ElevationMeters,
    Guid? StopId = null,
    string? Label = null);

public sealed record ElevationQueryResult(
    bool IsAvailable,
    IReadOnlyList<double?> ElevationsMeters,
    string? Message = null);

public interface IElevationService
{
    Task<ElevationQueryResult> GetElevationsMetersAsync(
        IReadOnlyList<ElevationSamplePoint> points,
        CancellationToken cancellationToken = default);
}
