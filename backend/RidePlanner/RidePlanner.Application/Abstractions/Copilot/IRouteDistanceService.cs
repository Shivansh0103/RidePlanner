namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Server-side authoritative driving distance calculation service.
/// Degrades gracefully to unavailable when route calculation fails or <2 stops exist.
/// </summary>
public interface IRouteDistanceService
{
    Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
        IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
        CancellationToken cancellationToken = default);
}

public sealed record VerifiedWaypoint(
    string PlaceId,
    double Latitude,
    double Longitude);

public sealed record RouteDistanceResult(
    bool IsAvailable,
    decimal? DistanceKm,
    string? UnavailableReason);
