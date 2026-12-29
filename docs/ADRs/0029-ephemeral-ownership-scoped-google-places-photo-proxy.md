# 29. Ephemeral Ownership-Scoped Google Places Photo Proxy

* Status: Approved
* Date: December 2026

## Context

To replace RidePlanner's text-heavy trip cards and stop views with real destination imagery, we evaluated stock photo APIs (Wikimedia/Unsplash) against **Google Places Photos (New)**. Checking the Google Maps Platform India pricing schedule confirmed a free tier of **7,000 photo media loads/month** (`Places API Place Details Photos (India)` / `Places Photo (India)`, \$2.10/1,000 thereafter) alongside **70,000/month** Essentials Place Details calls. However, Google Maps Platform Terms of Service prohibit permanently storing photo bytes or photo URLs in a database and require displaying `authorAttributions` wherever photos are shown, and the server API key must never be exposed to browsers.

## Decision

We decided to serve place photos through an **ephemeral, ownership-scoped backend proxy** (`PlacePhotosController`, `IPlacePhotoService`, `GooglePlacePhotoService`):

1. **Zero Database Storage & ToS Compliance**: Only `TripStop.PlaceId` is persisted in PostgreSQL. Photo metadata (`X-Goog-FieldMask: photos`, landscape-first ordering, capped at 6 photos per place) and image bytes are fetched ephemerally and never saved to disk or DB. Required `authorAttributions` are returned via URI-encoded `X-Photo-Attribution` / `X-Photo-Attribution-Uri` headers (CORS-exposed) and rendered as ultra-subtle corner credit text.
2. **Ownership & Cost Guardrails**: Both `GET /api/places/{placeId}/photos` and `GET /api/places/{placeId}/photo?maxWidth=400|640|1000&index=0..5` verify that `placeId` belongs to a stop owned by the authenticated user before calling Google, enforce an allowlist of image widths, apply a per-user `PlacePhoto` rate limit (`60 req / 60s`), and cache payloads in an isolated **50 MB** size-bounded `PlacePhotoCache` (`6 hr` TTL; `30 min` for misses).
3. **Authenticated Lazy Transport**: Because the proxy requires Bearer JWT auth, the frontend loads blobs via `apiClient` (`responseType: "blob"`), caches `Blob` objects in TanStack Query, and manages StrictMode-safe per-consumer `ObjectURL` lifecycles with `URL.revokeObjectURL` cleanup. Cards trigger loads via `IntersectionObserver` (keeping layout boxes mounted with a `<Skeleton>` until resolved so observers fire reliably), and multi-photo galleries fetch image bytes only for the active slide.
4. **Smart Cover Selection**: `selectCoverStopPlaceId` skips the departure origin (and matching return-to-origin stop on round trips) so trip cards and heroes showcase destinations like Jaipur or Leh rather than the starting city.

## Consequences

### Positive

- **Authentic Imagery at ₹0**: Real photos for exact `PlaceId`s — including remote towns, passes, and stays — safely within India's 7,000/mo free cap when paired with a hard GCP daily quota cap.
- **No Open Proxy / No Memory Bloat**: Non-owned `PlaceId`s return `404` with zero Google calls; isolated 50 MB cache protects Cloud Run RAM.
- **Graceful Degradation**: Disabled flags, missing keys, `429` limits, or places without photos return `204 No Content`, falling back seamlessly to Obsidian gradients.

### Negative

- Photo requests require authenticated `blob` fetches rather than plain `<img src>` tags, adding slight client memory overhead (mitigated by `URL.revokeObjectURL`).
- Visible attribution text must remain rendered wherever Google Places photos appear to stay compliant with Google Maps Platform Terms of Service.
