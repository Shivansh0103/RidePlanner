using Microsoft.EntityFrameworkCore;
using Npgsql;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Domain.Entities;

namespace RidePlanner.Infrastructure.Persistence;

public sealed class CopilotTripPersistence : ICopilotTripPersistence
{
    // EF Core's InMemory provider does not enforce relational unique indexes; serialize
    // check-then-insert only in non-relational mode so concurrent tests remain deterministic.
    private static readonly SemaphoreSlim NonRelationalIdempotencyGate = new(1, 1);

    private readonly RidePlannerDbContext _dbContext;

    public CopilotTripPersistence(RidePlannerDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Trip?> FindByIdempotencyKeyAsync(
        Guid ownerUserId,
        Guid approvalIdempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Trips
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t => t.OwnerUserId == ownerUserId && t.ApprovalIdempotencyKey == approvalIdempotencyKey,
                cancellationToken);
    }

    public async Task<PersistApprovedTripResult> PersistApprovedTripAsync(
        Trip trip,
        CancellationToken cancellationToken = default)
    {
        if (!_dbContext.Database.IsRelational())
        {
            await NonRelationalIdempotencyGate.WaitAsync(cancellationToken);
            try
            {
                if (trip.ApprovalIdempotencyKey.HasValue)
                {
                    var existing = await FindByIdempotencyKeyAsync(
                        trip.OwnerUserId,
                        trip.ApprovalIdempotencyKey.Value,
                        cancellationToken);

                    if (existing is not null)
                    {
                        return new PersistApprovedTripResult(Created: false, Trip: existing);
                    }
                }

                _dbContext.Trips.Add(trip);
                await _dbContext.SaveChangesAsync(cancellationToken);
                return new PersistApprovedTripResult(Created: true, Trip: trip);
            }
            finally
            {
                NonRelationalIdempotencyGate.Release();
            }
        }

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                _dbContext.Trips.Add(trip);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new PersistApprovedTripResult(Created: true, Trip: trip);
            }
            catch (DbUpdateException ex) when (IsApprovalIdempotencyUniqueViolation(ex) && trip.ApprovalIdempotencyKey.HasValue)
            {
                await transaction.RollbackAsync(cancellationToken);
                _dbContext.ChangeTracker.Clear();

                var existing = await FindByIdempotencyKeyAsync(
                    trip.OwnerUserId,
                    trip.ApprovalIdempotencyKey.Value,
                    cancellationToken);

                if (existing is not null)
                {
                    return new PersistApprovedTripResult(Created: false, Trip: existing);
                }

                throw;
            }
        });
    }

    private static bool IsApprovalIdempotencyUniqueViolation(DbUpdateException exception)
    {
        if (exception.InnerException is PostgresException pgEx &&
            pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return string.IsNullOrEmpty(pgEx.ConstraintName) ||
                   pgEx.ConstraintName.Contains("ApprovalIdempotencyKey", StringComparison.OrdinalIgnoreCase);
        }

        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) &&
               message.Contains("ApprovalIdempotencyKey", StringComparison.OrdinalIgnoreCase);
    }
}
