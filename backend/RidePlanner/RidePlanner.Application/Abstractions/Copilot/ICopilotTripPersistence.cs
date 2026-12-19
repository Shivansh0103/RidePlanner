using RidePlanner.Domain.Entities;

namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Atomic, race-safe persistence boundary for converting an approved ExpeditionDraft
/// into a Trip aggregate without introducing a database draft table.
/// </summary>
public interface ICopilotTripPersistence
{
    Task<Trip?> FindByIdempotencyKeyAsync(
        Guid ownerUserId,
        Guid approvalIdempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PersistApprovedTripResult> PersistApprovedTripAsync(
        Trip trip,
        CancellationToken cancellationToken = default);
}

public sealed record PersistApprovedTripResult(
    bool Created,
    Trip Trip);
