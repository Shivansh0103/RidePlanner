namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Server-side authoritative Google Places resolution and verification service.
/// </summary>
public interface IPlaceResolutionService
{
    Task<PlaceResolutionOutcome> ResolvePlaceAsync(
        string searchQuery,
        string? approximateLocation,
        CancellationToken cancellationToken = default);

    Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(
        string placeId,
        CancellationToken cancellationToken = default);
}

public enum PlaceResolutionStatus
{
    Resolved = 1,
    Ambiguous = 2,
    Unresolved = 3
}

public sealed record VerifiedPlaceResult(
    string PlaceId,
    string DisplayName,
    string FormattedAddress,
    double Latitude,
    double Longitude);

public sealed record PlaceResolutionOutcome(
    PlaceResolutionStatus Status,
    VerifiedPlaceResult? ResolvedPlace,
    IReadOnlyList<VerifiedPlaceResult> Candidates,
    string? WarningMessage);
