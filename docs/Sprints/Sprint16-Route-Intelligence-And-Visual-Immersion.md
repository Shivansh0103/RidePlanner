# Sprint 16 — Route Intelligence & Visual Immersion

**Status:** Complete  
**Sprint:** 16  
**Version Target:** v0.16.0  
**Theme:** Open-Meteo Weather Matrix (Forecast + Typical Conditions Archive), Road-Sampled Elevation Profiles, Rich Interactive Map Overhaul, and Google Places Photos for Visual Trip Cards  
**Prerequisites:** [Sprint 15 — AI Expedition Copilot & Structured Expedition Generation](./Sprint15-AI-Expedition-Copilot-Structured-Expedition-Generation.md) (Merged to `main` at `be5c26a`)

---

## 1. Sprint Goal

Transform RidePlanner from a text-heavy route organizer into a **visual, terrain- and weather-aware expedition cockpit**:

```text
Existing Persisted Trip + Verified TripStops (PlaceId, Lat/Lng, Dates)
        │
        ├─► Google Places Photos (New)  ──► Destination Hero Covers, Stop Thumbnails & Map Popover
        │     (India tier: 7,000 free/mo; ephemeral only, ToS-compliant, zero DB image storage)
        │
        ├─► Open-Meteo Weather API      ──► Forecast Matrix (≤16 days) / Climate Archive (>16 days)
        │     (Keyless, free non-commercial; provider-agnostic IWeatherService)
        │
        ├─► Open-Meteo Elevation API    ──► Road-Sampled Elevation Profile, Climb/Descent & AMS Zones
        │     (Sampled along existing routeService.ts path; IElevationService)
        │
        └─► Interactive Map Overhaul    ──► Category Markers, Day-Colored Legs, Day Filter,
                                            Terrain/Satellite Toggle, Rich InfoWindow & Elevation Hover Sync
```

> **Core Architectural Principles:**
> 1. **Zero new paid infrastructure:** Reuse existing Google Maps Platform India free tiers for **Place Photos** (`7,000/mo` free), **Place Details Essentials** (`70,000/mo` free), and **Routes Essentials** (`70,000/mo` free), paired with keyless **Open-Meteo** for weather & elevation.
> 2. **Provider-agnostic abstractions & graceful degradation:** Weather, elevation, and photo providers sit behind clean Application interfaces (`IWeatherService`, `IElevationService`, `IPlacePhotoService`) following the Sprint 15 pattern (`ADR-0024`, `ADR-0026`). External outages or quota limits never break the Trip Cockpit.
> 3. **Zero database schema migration required:** Sprint 16 runs purely read-through with bounded `IMemoryCache` caching and client-side TanStack Query caching. Only existing `TripStop.PlaceId` and coordinates are used — keeping PostgreSQL clean and strictly compliant with Google Maps Platform ToS (no persisted Google photo bytes or URLs).

---

## 2. Why This Sprint Matters (Verified Baseline v0.15.0)

Post-Sprint 15 review identified two clear opportunities that belong together:
1. **Weather & Elevation Intelligence (Roadmap):** Riders planning mountain and multi-day trips need proactive visibility into freezing passes, monsoon risk, wind exposure, total climb/descent, and high-altitude (>3,000 m) Acute Mountain Sickness (AMS) zones.
2. **Visual Immersion Gap:** The current UI is structurally strong but visually text-heavy:
   - [TripCard.tsx](../../frontend/src/features/trips/components/TripCard.tsx) renders CSS radial gradients instead of real destination cover photography.
   - [Map.tsx](../../frontend/src/shared/maps/Map.tsx) lacks Terrain/Satellite toggles, day filters, and rich stop popover cards.
   - [StopMarker.tsx](../../frontend/src/shared/maps/components/StopMarker.tsx) renders plain numbered circles with no category icon or color distinction (`Fuel`, `Food`, `Hotel`, `Attraction`, `Break`, `Checkpoint`, `Destination`).
   - [RouteLayer.tsx](../../frontend/src/shared/maps/RouteLayer.tsx) draws a single flat indigo polyline across the entire trip with no day-by-day color coding or active-leg highlight.
   - [placesService.ts](../../frontend/src/shared/maps/services/placesService.ts) fetches only `["id", "displayName", "formattedAddress", "location"]` — zero photos anywhere in the app.
   - **Key Existing Leverage:** [routeService.ts](../../frontend/src/shared/maps/services/routeService.ts) **already returns `route.path`, `distanceMeters`, `durationMillis`, and `legs`**. We can power day-colored route legs and road-accurate elevation sampling without adding extra paid Routes API calls.

---

## 3. Scope Breakdown (4 Cohesive Pillars)

### Pillar 1 — Route Weather Matrix (Open-Meteo)
- **Provider Choice:** **Open-Meteo** (free non-commercial tier, zero API key, 16-day forecast horizon, multi-year historical archive, batch multi-coordinate queries, DEM mountain lapse-rate adjustment).
- **Date-Window Strategy:**
  - **Within 16 days (`Forecast`):** Open-Meteo Forecast API (`/v1/forecast`) returning daily high/low temperature, precipitation probability & mm, max wind speed/gusts, WMO weather code, and sunrise/sunset.
  - **Beyond 16 days (`TypicalConditions`):** Open-Meteo Historical Archive API (`/v1/archive`) fetching the same calendar window from the prior year, clearly badged as **"Typical Conditions"** (historical reference, not a live forecast).
  - **Past / Completed Trips (`Historical`):** Optional factual conditions summary for the trip's actual dates.
- **Hazard Classification (Deterministic Domain Logic):**
  - Pure server-side classifier deriving structured advisory badges per stop/day:
    - `Freezing` (`minTempC <= 0`)
    - `HeavyRain` (`precipProbPct >= 70` or `precipMm >= 15`)
    - `HighWind` (`windKmh >= 40`)
    - `SnowOrFog` (mapped from WMO codes: fog `45/48`, snow/sleet `71–77`, `85–86`, thunderstorms `95–99`)
- **UI Placement:**
  - Compact **Weather & Peak Altitude strip** inside `TripDetailsPage` **Overview** tab (current/departure snapshot + top hazard alert badge if any).
  - Full **Route Weather Matrix** card inside the **Itinerary** tab (synced with day filter, respecting `UserProfile.DistanceUnit` and temp units °C default with optional °F display).
- **Daylight Riding Window:**
  - Derived straight from Open-Meteo's `sunrise` and `sunset` fields already returned in the daily query.
  - Displays compact daylight span (e.g., `06:12 – 17:45 · 11h 33m daylight`) per day/stop and a subtle advisory hint when that day's planned driving time leaves minimal daylight margin (e.g., `>= 75%` of daylight or late finish in mountain/winter conditions).

### Pillar 2 — Interactive Route Elevation Profile (Open-Meteo)
- **Road-Accurate Sampling:**
  - Accepts ordered stops (fallback) or **downsampled road path points** (up to **100 points**, preserving start/end and every stop vertex) already returned by client [routeService.ts](../../frontend/src/shared/maps/services/routeService.ts).
  - Calls **Open-Meteo Elevation API** (`/v1/elevation`, Copernicus DEM `GLO-90` 90 m resolution) in a single batched request.
- **Derived Terrain Metrics (Deterministic):**
  - Min/max elevation, peak pass marker (coordinates + elevation), total ascent (gain) & total descent (loss) in meters/feet.
  - Segment gradient % highlights (flagging steep climbs `>= 8%`).
  - **High-Altitude AMS Warning Zones:** Highlighted bands above **3,000 m** (moderate caution) and **4,000 m** (extreme altitude alert).
- **Charting Approach (Zero New Dependency):**
  - Lightweight custom **responsive SVG elevation chart** styled natively for Obsidian Dark & Light themes — zero bundle bloat (no charting library currently exists in [frontend/package.json](../../frontend/package.json)).
  - **Bidirectional Map Sync:** Hovering/dragging along the elevation SVG emits `{ latitude, longitude, elevationMeters, distanceFromStartKm }` to render a live pulsing **ghost cursor marker** on the Google Map polyline (extending `ADR-0014` bidirectional sync).

### Pillar 3 — Rich Interactive Map Overhaul
- **Extended `MapStop` Contract** ([map.ts](../../frontend/src/shared/maps/types/map.ts)):
  - Add optional `category`, `placeId`, `arrivalDate`, `departureDate`, `dayNumber`, `displayOrder`, and `notes`.
- **Category-Styled Markers** ([StopMarker.tsx](../../frontend/src/shared/maps/components/StopMarker.tsx)):
  - Distinct icon + color accent per `TripStopCategory` (`Destination`, `Hotel`, `Fuel`, `Food`, `Break`, `Attraction`, `Checkpoint`).
  - Subtle Start (`flag`) / Finish (`checkered`) distinction and selected pulsing halo.
  - Keep compact accessible labels and crisp contrast in both Dark and Light themes.
- **Day-Colored Route Legs, Filter Chips & Saddle-Time Pills** ([RouteLayer.tsx](../../frontend/src/shared/maps/RouteLayer.tsx)):
  - Slice `route.path` per leg using existing stop indices / nearest vertex projection, coloring each day consistently from an accessible palette (`Day 1`, `Day 2`, …).
  - Interactive filter chips overlaid cleanly on the map container: `All Days` | `Day 1 · 284 km · 6h 15m` | `Day 2 · …` — summing `distanceMeters` and `durationMillis` from existing `route.legs` per day so riders can spot heavy saddle-time days right alongside weather and altitude. Clicking a chip dims inactive legs, isolates active stops, and auto-fits bounds.
- **Map Style / Layer Switcher** ([Map.tsx](../../frontend/src/shared/maps/Map.tsx)):
  - Compact floating control: **Map** (Obsidian Dark / Light), **Terrain** (topography & contours — essential for mountain rides), and **Satellite**.
- **Rich Stop Popover Card (`InfoWindow` / Overlay Card):**
  - Clicking a marker opens a sleek Obsidian glass card showing:
    - Lazy-loaded **Place Photo thumbnail** (with category/gradient fallback + Google attribution).
    - Stop name, category chip, and day/dates.
    - Weather chip (temp range + condition icon + hazard pill if present) & stop elevation.
    - Leg distance & estimated drive time from previous stop (from existing `route.legs`).
    - Quick actions: **"View in Timeline"** / **"Edit Stop"**.
- **Elevation Cursor Marker:**
  - Ghost indicator synced to hover position on the Elevation Profile SVG.

### Pillar 4 — Google Places Photos & Visual Trip Cards
- **Cost & Pricing Basis (Verified for Google Maps Platform India):**
  - **Places API Place Details Photos (India)** / **Places Photo (India):** **7,000 free requests/month**, then \$2.10 / 1,000 (0–5M tier).
  - **Places API Place Details Essentials (India):** **70,000 free requests/month**, then \$1.50 / 1,000.
  - *Important SKU Guard:* Requesting `photos` metadata in Place Details (New) must stay separate from Pro/Enterprise fields so basic Place Details requests do not upgrade tiers unintentionally.
- **ToS Compliance (Non-Negotiable):**
  - **Never** persist Google photo URLs or image bytes in PostgreSQL.
  - Store only `PlaceId` (already persisted on `TripStop`).
  - Render required **Google photo attribution** (`authorAttributions`) whenever a Places photo is displayed.
- **Where Photos Appear (Strict Lazy-Loading & Caps):**
  1. **Trips Hub (`TripCard.tsx`) & Trip Hero Banner (`TripDetailsPage.tsx`):** Cover photo chosen via **Smart Cover Photo Priority** — first stop with a `PlaceId` in order: **`Destination` → `Attraction` → `Checkpoint` → last stop with a `PlaceId`** (avoiding showing a home-city origin or fuel stop as the trip hero). Uses `maxWidthPx: 640` (card) / `1000` (hero), falling back cleanly to the existing Obsidian status gradient.
  2. **Stop Cards (`TripStopCard.tsx`) & Map Popover:** Compact single thumbnail (`maxWidthPx: 400`), fetched lazily via `IntersectionObserver` / on-click with TanStack Query caching (`staleTime: 24h`) and zero auto-prefetch loops.
  3. **Optional Photo Preview Modal:** Clicking a photo opens a clean lightbox showing attribution (single photo by default — no multi-photo gallery prefetch).
- **Hard Cost Guardrails & Auth Transport:**
  - Backend photo proxy endpoint (`GET /api/places/{placeId}/photo`) keeps the server-side `GoogleMapsServer:ApiKey` secret, caches photo bytes in `IMemoryCache` with bounded size/TTL (e.g., max 50 MB / 1–6 hr TTL, respecting short-lived caching guidance), clamps `maxWidth` to an allowlist (`400`, `640`, `1000`), and returns `Cache-Control: private, max-age=3600` + `X-Photo-Attribution` header.
  - Because the endpoint requires **Bearer JWT auth** (`[Authorize]`), plain `<img src="...">` tags cannot authenticate or read `X-Photo-Attribution`. Frontend loads images via `apiClient` (`responseType: "blob"`), converts to `URL.createObjectURL(blob)` (revoking on cleanup/unmount), and reads the attribution header from the response (expose `X-Photo-Attribution` via CORS `WithExposedHeaders` for non-proxy local/cross-origin setups).
  - Configure a hard **daily GCP quota cap** on the Place Photos SKU (e.g., `200 req/day` ≈ `6,000/mo`, safely under the `7,000/mo` free cap).

### Explicitly Out of Scope (Deferred to Later Sprints)
- GPX/KML export & 1-click Google/Apple Maps turn-by-turn handoff (**Sprint 17**).
- Offline IndexedDB snapshot persistence & PWA service worker (**Sprint 18**).
- Shared expeditions, RBAC, SignalR real-time sync, and group expenses (**Sprints 19–21**).
- Feeding weather/altitude hazards into Copilot adaptive packing recommendations (**Sprint 22** — DTOs designed cleanly now so that integration is trivial later).
- User-uploaded custom trip cover photos / cloud object storage.
- Paid commercial Open-Meteo plan (non-commercial free tier applies while RidePlanner is non-commercial; `IWeatherService` / `IElevationService` abstraction allows swapping to Google Weather/Elevation APIs if RidePlanner is ever monetized).

---

## 4. Backend Design (`RidePlanner.Application` / `Infrastructure` / `Api`)

### 4.1 Provider-Independent Abstractions (`RidePlanner.Application/Abstractions/RouteIntelligence/`)
- `IWeatherService`
  - `Task<WeatherMatrixResult> GetTripWeatherAsync(IReadOnlyList<WeatherStopRequest> stops, CancellationToken ct)`
- `IElevationService`
  - `Task<ElevationProfileResult> GetElevationProfileAsync(IReadOnlyList<ElevationSamplePoint> points, CancellationToken ct)`
- `IPlacePhotoService`
  - `Task<PlacePhotoMetadata?> GetPrimaryPhotoMetadataAsync(string placeId, CancellationToken ct)`
  - `Task<PlacePhotoContent?> GetPhotoMediaAsync(string photoName, int maxWidthPx, CancellationToken ct)`

Zero vendor types (`OpenMeteo`, `Google`) leak into Domain or Application.

### 4.2 Features & Queries (`RidePlanner.Application/Features/RouteIntelligence/`)
- `GetTripWeatherQuery(Guid TripId)` → owner-scoped via `ITripRepository.GetTripForOwnerAsync` (`404` for non-owners), gathers stops with coordinates, calls `IWeatherService`, classifies deterministic hazards, returns `TripWeatherResponse`.
- `GetTripElevationQuery(Guid TripId, IReadOnlyList<ElevationSamplePoint>? PathPoints)` → validates trip ownership and bounds (`<= 100` points), falls back to ordered `TripStop` coordinates if no path points supplied, calls `IElevationService`, computes ascent/descent, peak, gradients, and AMS zones (`>3,000 m`, `>4,000 m`).
- `GetPlacePhotoQuery(string PlaceId, int MaxWidthPx)` → validates `MaxWidthPx` against allowlist (`400`, `640`, `1000`), verifies `PlaceId` belongs to a stop owned by the current user (prevents turning the backend into an open anonymous photo proxy!), resolves primary photo metadata + media via `IPlacePhotoService`, returns bytes + `ContentType` + attribution.

### 4.3 Infrastructure Implementations (`RidePlanner.Infrastructure/RouteIntelligence/`)
- `OpenMeteoWeatherService`:
  - Typed `HttpClient` with bounded timeout (`8s`), 1 retry on transient `5xx`/network drop, `IMemoryCache` TTL (`60 min` for `Forecast`, `24 hr` for `TypicalConditions` archive).
  - Batches stops cleanly; automatically selects `/v1/forecast` (≤16 days from today) vs. `/v1/archive` (prior-year same-week window for far-out trips).
  - Note: Open-Meteo `daily` fields requested minimally: `weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum,wind_speed_10m_max,sunrise,sunset`.
- `OpenMeteoElevationService`:
  - Typed `HttpClient` calling `/v1/elevation?latitude=...&longitude=...` (single batch for up to `100` sampled points), `IMemoryCache` TTL (`24 hr`, terrain does not change).
- `GooglePlacePhotoService`:
  - Reuses existing `GoogleMapsServer:ApiKey` (update GCP key API restriction if needed to ensure Place Details / Photos access).
  - Requests strictly `photos` metadata in a dedicated Essentials (IDs Only) call (`X-Goog-FieldMask: photos`), caches photo metadata (`IMemoryCache`, `6 hr` TTL) and resized photo bytes (`IMemoryCache` with `SizeLimit` entry size accounting, `6 hr` TTL) — gracefully returns `null` (`204`/`404`) when unconfigured, missing photo, or quota-limited.
  - Emits privacy-safe structured logs (cache hit/miss, status, latency — never API keys).

### 4.4 API Endpoints (`RouteIntelligenceController`, `[Authorize]`)
| Endpoint | Method | Purpose | Error / Degradation |
|---|---|---|---|
| `/api/trips/{tripId}/weather` | `GET` | Route Weather Matrix for owner's trip stops | Partial stop errors allowed; `503` if upstream entirely unreachable |
| `/api/trips/{tripId}/elevation` | `POST` | Elevation profile for owner's trip (accepts optional downsampled road `path` points, `<= 100`) | Graceful empty/unavailable status; `400` if `>100` points or invalid coords |
| `/api/places/{placeId}/photo?maxWidth=640` | `GET` | Auth- & ownership-scoped Places photo proxy (`400`/`640`/`1000`) | `204 No Content` if no photo / disabled (UI shows gradient fallback) |
| `/api/places/{placeId}/photo/meta` | `GET` | *(Optional)* Attribution & availability check if needed separately | `204 No Content` if none |

> **Security Note:** Restricting `/api/places/{placeId}/photo` to `PlaceId`s referenced by the authenticated user's trips prevents arbitrary external scraping/abuse of your 7,000/mo free Google photo quota. Also attach a lightweight per-user rate limiter following Sprint 15's pattern.

### 4.5 Configuration (`appsettings.json` — All Optional, Non-Blocking Startup)
```json
"RouteIntelligence": {
  "Weather": {
    "Enabled": true,
    "ForecastBaseUrl": "https://api.open-meteo.com/v1",
    "ArchiveBaseUrl": "https://archive-api.open-meteo.com/v1",
    "TimeoutSeconds": 8,
    "ForecastCacheMinutes": 60,
    "ArchiveCacheMinutes": 1440
  },
  "Elevation": {
    "Enabled": true,
    "BaseUrl": "https://api.open-meteo.com/v1",
    "TimeoutSeconds": 8,
    "MaxSamplePoints": 100,
    "CacheMinutes": 1440
  },
  "PlacePhotos": {
    "Enabled": true,
    "CacheMinutes": 360,
    "MaxCachedEntries": 150,
    "DefaultMaxWidthPx": 640
  }
}
```
Missing config or disabled flags **must never** block startup (`ProductionConfigurationValidator` remains unchanged for optional external APIs).

---

## 5. Frontend Design (`frontend/src/features/routeIntelligence/` + `shared/maps/`)

### 5.1 New Feature Slice: `features/routeIntelligence/`
- `api/routeIntelligenceApi.ts` — typed calls to `/weather`, `/elevation`, and authenticated photo blob loader (`responseType: "blob"` + `X-Photo-Attribution` extraction, returning an object URL with cleanup helper to prevent leaks).
- `hooks/useTripWeather.ts`, `hooks/useTripElevation.ts`, `hooks/usePlacePhoto.ts` — TanStack Query hooks (`staleTime`: 30 min weather, 24 hr elevation, 6 hr photo, `retry: 1`, disabled when `<1`/`<2` valid stops).
- `utils/downsamplePath.ts` — evenly downsamples `route.path` to `<= 100` points while **preserving every stop coordinate** and computing cumulative `distanceFromStartKm` (Haversine).
- `utils/selectCoverStop.ts` — smart cover stop picker (`Destination` → `Attraction` → `Checkpoint` → last stop with a `PlaceId`).
- `utils/dailyRouteStats.ts` — aggregates `distanceMeters` and `durationMillis` per day from existing `route.legs` and evaluates daylight-margin hints against Open-Meteo `sunrise`/`sunset`.
- `components/WeatherMatrixCard.tsx` — horizontal/grid day-grouped stop weather strip with condition icons, temp range, rain %, wind speed, **daylight window + sunset-margin hint**, **daily distance/saddle-time pill**, hazard chips, and clear **`Forecast`** vs. **`Typical Conditions`** badge.
- `components/OverviewConditionsStrip.tsx` — compact telemetry strip for `TripDetailsPage` Overview tab (max/min temp range, peak altitude, AMS indicator if `>3,000 m`, rain risk).
- `components/ElevationProfileChart.tsx` — responsive custom SVG area chart:
  - Gridlines & unit-aware axis labels (`m` / `ft`, `km` / `mi`).
  - Subtle high-altitude shaded bands (`>3,000 m` amber, `>4,000 m` crimson).
  - Stop vertical ticks + clickable/hoverable peak pass callout.
  - Pointer hover crosshair emitting `onHoverPoint(point | null)` to move the map's ghost cursor marker.
- `components/PlacePhotoBanner.tsx` & `components/PlacePhotoThumbnail.tsx` — lazy-loaded (`IntersectionObserver`) photo components with skeleton shimmer, attribution chip/tooltip, and Obsidian gradient/category-icon fallback.

### 5.2 Upgrades to Existing Components
- `shared/maps/types/map.ts`: Extend `MapStop` with `category`, `placeId`, `arrivalDate`, `departureDate`, `dayNumber`, `displayOrder`, `notes`.
- `shared/maps/components/StopMarker.tsx`: Category icon + color accent + Start/Finish badge + hover scale.
- `shared/maps/RouteLayer.tsx`: Day-colored polylines + dimmed inactive segments + highlighted selected leg.
- `shared/maps/components/StopInfoPopover.tsx` *(new)*: Rich marker click popover card (photo, weather chip, elevation, leg distance/ETA, category, quick actions).
- `shared/maps/components/MapControlsOverlay.tsx` *(new)*: Floating `All Days / Day N` filter chips + `Map / Terrain / Satellite` switcher.
- `shared/maps/components/ElevationCursorMarker.tsx` *(new)*: Pulsing ghost dot synced to elevation chart hover.
- `shared/maps/Map.tsx`: Wire new optional props (`dayFilter`, `mapTypeId`, `weatherByStopId`, `elevationCursor`, `showControls`) while staying backwards-compatible with any existing callers.
- `features/trips/components/TripCard.tsx`: Render `PlacePhotoBanner` header (lazy-loaded, fallback to existing status gradient) + optional peak/day badge.
- `features/trips/pages/TripDetailsPage.tsx`:
  - Add destination cover banner (with subtle dark gradient overlay so text contrast remains razor-sharp in both themes).
  - Add `OverviewConditionsStrip` on `overview` tab.
  - Place `ElevationProfileChart` directly beneath the sticky map and `WeatherMatrixCard` inside `itinerary` tab (keeping the 10-tab navigation clean — no 11th tab).
- `features/tripStops/components/TripStopCard.tsx`: Optional compact square `PlacePhotoThumbnail` + inline weather mini-chip when data is loaded.

### 5.3 Multi-Theme & Responsive Requirements
- Verify every new surface (SVG chart fills, hazard badges, photo scrim overlays, map control chips, `StopInfoPopover`) in both **Obsidian Dark** and **Obsidian Light** themes.
- Ensure touch/click usability on mobile viewports (horizontal scroll for weather matrix & day filter chips, tap-to-inspect on elevation chart).

---

## 6. Architecture Decision Records (To Create During Execution)

Following `ADR-0027`, standalone ADR files have been added under [docs/ADRs/](../ADRs):
- [0028 — Open-Meteo Behind Provider-Agnostic `IWeatherService` & `IElevationService`](../ADRs/0028-open-meteo-weather-and-elevation-providers.md)
- [0029 — Ephemeral Ownership-Scoped Google Places Photo Proxy](../ADRs/0029-ephemeral-ownership-scoped-google-places-photo-proxy.md)

---

## 7. Pre-Implementation Checklist (GCP & Verification)

1. Verify `GoogleMapsServer:ApiKey` in GCP Console allows Places API (New) Photo requests (Essentials IDs-only metadata call + Photo media call).
2. Set a **hard daily quota cap** on `Place Details Photos` / `Places Photo` (e.g., `200/day` ≈ `6,000/mo`) and verify billing alert thresholds remain active.
3. Confirm Open-Meteo `forecast` & `archive` & `elevation` JSON schemas against live sample responses for an Indian mountain route (e.g., Manali → Leh via Baralacha La) before locking parser logic.
4. Keep `Sprint 15` deployed & healthy on `main` (create branch `sprint_16` from `main`).

---

## 8. Suggested Implementation Sequence

1. **Phase 1 — Backend Abstractions & Open-Meteo Services:**
   - `IWeatherService`, `IElevationService`, DTOs, hazard classifier, `OpenMeteoWeatherService` (forecast + archive), `OpenMeteoElevationService`, `IMemoryCache` caching, and unit tests.
2. **Phase 2 — Backend Google Places Photo Proxy:**
   - `IPlacePhotoService`, `GooglePlacePhotoService`, owner-scoped `GetPlacePhotoQuery`, bounded memory cache with `SizeLimit`, `RouteIntelligenceController`, rate limit policy, and tests.
3. **Phase 3 — Frontend Map Overhaul:**
   - Extended `MapStop`, category `StopMarker`, day-colored `RouteLayer`, `MapControlsOverlay` (day filter + Map/Terrain/Satellite), `StopInfoPopover`, and `ElevationCursorMarker`.
4. **Phase 4 — Weather Matrix & Elevation Profile UI:**
   - `features/routeIntelligence/` hooks, `downsamplePath`, `WeatherMatrixCard`, `OverviewConditionsStrip`, custom SVG `ElevationProfileChart` wired to live map cursor sync.
5. **Phase 5 — Place Photos & Visual Cards:**
   - Lazy `PlacePhotoBanner` on `TripCard` + `TripDetailsPage` hero header, `PlacePhotoThumbnail` on `TripStopCard` + `StopInfoPopover`, attribution chip, gradient fallbacks.
6. **Phase 6 — Verification, Polish & Docs:**
   - Backend unit + integration tests, frontend Vitest suites (path downsampling, SVG chart math/hover, weather forecast vs archive badges, photo fallback/attribution, map controls), Dark/Light theme QA, ADRs `0028`–`0029`, ChangeLog & Readme updates.

---

## 9. Definition of Done

1. **Weather Matrix** displays live forecasts (≤16 days) and clearly badged historical **`Typical Conditions`** (>16 days) per stop via Open-Meteo with deterministic hazard badges (`Freezing`, `HeavyRain`, `HighWind`, `SnowOrFog`), **daylight riding window + sunset-margin hints**, and unit consistency.
2. **Elevation Profile** samples along the actual driving polyline (`<= 100` points), renders total ascent/descent, peak altitude, steep grades, and `>3,000 m` / `>4,000 m` AMS zones in a custom responsive SVG chart with live hover sync to the Google Map.
3. **Rich Map** renders category-styled markers, day-colored legs, interactive `All Days / Day N · distance · time` filter chips, `Map / Terrain / Satellite` switching, and rich stop click popovers with photo, weather, elevation, and leg distance/ETA.
4. **Place Photos** appear cleanly on `TripCard` (via smart cover priority `Destination → Attraction → Checkpoint → last stop with PlaceId`), `TripDetailsPage` hero, `TripStopCard`, and `StopInfoPopover` via the ownership-scoped backend proxy (fetched via Bearer-authenticated `blob` → `ObjectURL` with cleanup), lazy loading, `X-Photo-Attribution` display, zero DB image persistence, graceful gradient fallbacks, and GCP quota caps configured.
5. **Resilience & Non-Regression:** Missing/failing Open-Meteo or Google photo calls degrade gracefully without breaking the cockpit; all backend tests, frontend Vitest tests, ESLint, and Release builds pass.
6. **Documentation:** ADRs `0028`–`0029`, `ChangeLog.md`, `Readme.md`, and `Future-Sprints-Roadmap.md` updated on completion.

---

## 10. Closeout Notes & Follow-Up (`Sprint 16.5`)

- **Delivered & Verified:**
  - Backend: `RidePlanner.Application.Tests` **97/97 passed**, `OpenMeteoServicesTests` **4/4 passed**, `GooglePlacePhotoServiceTests` **5/5 passed** (`-c Release`). Zero DB migrations or new Cloud Run/Vercel env vars required.
  - Frontend: ESLint **0 errors** across all Sprint 16 files, Vitest `routeIntelligence` (**3/3 files · 6/6 passed**) and `mapRouteUtils` (**4/4 passed**), full `tsc -b && vite build` clean.
  - Standalone ADRs: [0028](../ADRs/0028-open-meteo-weather-and-elevation-providers.md) & [0029](../ADRs/0029-ephemeral-ownership-scoped-google-places-photo-proxy.md).
- **Post-Sprint Reflection → Sprint 16.5 (Next Active):**
  - After live review of the feature-rich cockpit, consolidating the 10 flat trip tabs into 5–6 calmer groups, reducing duplicate telemetry surfaces via progressive disclosure, humanizing "sci-fi cockpit" labels, and reserving colored pills for alerts/actions is queued as **Sprint 16.5 — UX Simplification & Visual Calm**.
