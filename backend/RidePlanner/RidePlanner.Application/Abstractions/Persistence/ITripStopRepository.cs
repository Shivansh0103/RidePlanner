using RidePlanner.Domain.Entities;

namespace RidePlanner.Application.Abstractions.Persistence;

public interface ITripStopRepository
{
    Task<IReadOnlyList<TripStop>> GetByTripIdAsync(
        Guid tripId,
        CancellationToken cancellationToken = default);

    Task<TripStop?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsForOwnerByPlaceIdAsync(
        string placeId,
        Guid ownerUserId,
        CancellationToken cancellationToken = default);

    void Add(TripStop tripStop);

    void Remove(TripStop tripStop);

    Task ReorderAsync(
        Guid tripId,
        IReadOnlyList<Guid> orderedStopIds,
        CancellationToken cancellationToken = default);
}