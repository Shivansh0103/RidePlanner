using System.Collections.Concurrent;

namespace RidePlanner.Infrastructure.Copilot;

/// <summary>
/// Thread-safe, in-memory cooldown tracker (lightweight circuit breaker) for Gemini models.
/// Temporarily deprioritizes models experiencing repeated transient 503/429/timeout spikes
/// so subsequent requests start directly on a healthy fallback model without wasting latency.
/// </summary>
public sealed class GeminiModelCooldownTracker
{
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly ConcurrentDictionary<string, ModelHealthState> _stateByModel =
        new(StringComparer.OrdinalIgnoreCase);

    public GeminiModelCooldownTracker()
        : this(() => DateTimeOffset.UtcNow)
    {
    }

    internal GeminiModelCooldownTracker(Func<DateTimeOffset> utcNow)
    {
        _utcNow = utcNow;
    }

    public IReadOnlyList<string> OrderCandidatesByHealth(IReadOnlyList<string> candidates)
    {
        if (candidates.Count <= 1)
        {
            return candidates;
        }

        var now = _utcNow();
        var healthy = new List<string>(candidates.Count);
        var cooling = new List<(string Model, DateTimeOffset Until)>();

        foreach (var model in candidates)
        {
            if (_stateByModel.TryGetValue(model, out var state) &&
                state.CooldownUntilUtc.HasValue &&
                state.CooldownUntilUtc.Value > now)
            {
                cooling.Add((model, state.CooldownUntilUtc.Value));
            }
            else
            {
                healthy.Add(model);
            }
        }

        if (cooling.Count == 0)
        {
            return candidates;
        }

        // Keep healthy models first in configured priority order;
        // append cooling models last (earliest cooldown expiry first) so requests never drop all candidates.
        healthy.AddRange(cooling.OrderBy(x => x.Until).Select(x => x.Model));
        return healthy;
    }

    public bool RecordTransientFailure(
        string model,
        int failureThreshold,
        TimeSpan cooldownDuration)
    {
        if (string.IsNullOrWhiteSpace(model) || failureThreshold <= 0 || cooldownDuration <= TimeSpan.Zero)
        {
            return false;
        }

        var now = _utcNow();
        var enteredCooldown = false;

        _stateByModel.AddOrUpdate(
            model,
            _ =>
            {
                if (failureThreshold == 1)
                {
                    enteredCooldown = true;
                    return new ModelHealthState(1, now.Add(cooldownDuration));
                }

                return new ModelHealthState(1, null);
            },
            (_, existing) =>
            {
                var nextFailures = existing.CooldownUntilUtc.HasValue && existing.CooldownUntilUtc.Value <= now
                    ? 1
                    : existing.ConsecutiveFailures + 1;

                if (nextFailures >= failureThreshold)
                {
                    var alreadyCooling = existing.CooldownUntilUtc.HasValue && existing.CooldownUntilUtc.Value > now;
                    enteredCooldown = !alreadyCooling;
                    return new ModelHealthState(nextFailures, now.Add(cooldownDuration));
                }

                return new ModelHealthState(nextFailures, null);
            });

        return enteredCooldown;
    }

    public void RecordSuccess(string model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return;
        }

        _stateByModel.TryRemove(model, out _);
    }

    public bool IsInCooldown(string model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return false;
        }

        return _stateByModel.TryGetValue(model, out var state) &&
               state.CooldownUntilUtc.HasValue &&
               state.CooldownUntilUtc.Value > _utcNow();
    }

    private sealed record ModelHealthState(
        int ConsecutiveFailures,
        DateTimeOffset? CooldownUntilUtc);
}
