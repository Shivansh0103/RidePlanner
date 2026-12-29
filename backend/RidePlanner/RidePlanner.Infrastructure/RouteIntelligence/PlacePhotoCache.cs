using Microsoft.Extensions.Caching.Memory;

namespace RidePlanner.Infrastructure.RouteIntelligence;

/// <summary>
/// Dedicated size-bounded in-memory cache for ephemeral Google Places photo bytes and metadata.
/// Isolated from the global IMemoryCache so photo payloads can never evict unrelated data or grow unbounded.
/// </summary>
public sealed class PlacePhotoCache : IDisposable
{
    public const long DefaultSizeLimitBytes = 50L * 1024 * 1024; // 50 MB

    private readonly MemoryCache _cache;

    public PlacePhotoCache(long sizeLimitBytes = DefaultSizeLimitBytes)
    {
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = sizeLimitBytes
        });
    }

    public bool TryGet<T>(string key, out T? value) => _cache.TryGetValue(key, out value);

    public void Set<T>(string key, T value, long sizeBytes, TimeSpan ttl)
    {
        var safeSize = Math.Max(1, sizeBytes);
        _cache.Set(key, value, new MemoryCacheEntryOptions
        {
            Size = safeSize,
            AbsoluteExpirationRelativeToNow = ttl
        });
    }

    public void Dispose() => _cache.Dispose();
}
