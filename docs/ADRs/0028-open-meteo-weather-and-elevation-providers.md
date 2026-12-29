# 28. Open-Meteo Behind Provider-Agnostic Weather and Elevation Abstractions

* Status: Approved
* Date: December 2026

## Context

Sprint 16 adds route weather intelligence (daily forecasts, hazard classification, daylight windows) and road-sampled elevation profiles (climb/descent, steep grades, high-altitude AMS zones). While Google Maps Platform offers both a Weather API and Elevation API with generous India free tiers (`70,000/mo` Weather Essentials, `35,000/mo` Elevation Pro), Google Weather API currently caps daily forecasts at **10 days** with only **24 hours** of history — missing multi-month road trips (e.g., planning a June Ladakh ride in December) unless BigQuery historical datasets are used.

## Decision

We decided to isolate weather and elevation behind **provider-agnostic abstractions** in `RidePlanner.Application` (`IWeatherService`, `IElevationService`) and implement **Open-Meteo** in `RidePlanner.Infrastructure` as the initial provider:

1. **Zero Vendor Leakage**: MediatR queries, hazard classification (`WeatherHazardClassifier`), and elevation math (`ElevationProfileCalculator`) operate strictly on RidePlanner-owned DTOs.
2. **Forecast + Typical Conditions Archive**: `OpenMeteoWeatherService` routes stops within 15 days ahead to `/v1/forecast` (including `precipitation_probability_max`) and stops further out to `/v1/archive` using the prior year's same calendar dates (leap-day safe, omitting `precipitation_probability_max` for ERA5 compatibility), clearly surfaced as **`Typical Conditions`**.
3. **Road-Sampled Elevation**: `OpenMeteoElevationService` batches up to 100 coordinates sampled from the client's existing `routeService.ts` driving polyline in a single keyless request (Copernicus DEM `GLO-90`), avoiding extra paid Google Routes or Elevation calls.
4. **Caching & Graceful Degradation**: Responses are cached in `IMemoryCache` (60 min forecast, 24 hr archive/elevation) with bounded timeouts, a single transient retry, and optional non-blocking configuration flags.

## Consequences

### Positive

- **Better Trip-Planning Horizon**: 16-day forecasts plus free historical climate reference for far-out trips, plus mountain DEM elevation correction.
- **Zero Extra API Keys or Billing Surface**: Open-Meteo requires no credentials and works immediately across local, CI, and Cloud Run environments.
- **Easy Provider Swap**: If RidePlanner is ever monetized commercially, switching from Open-Meteo to Google Weather/Elevation APIs requires only new Infrastructure implementations behind `IWeatherService` / `IElevationService`.

### Negative

- Open-Meteo's free tier is strictly **non-commercial** (10,000 calls/day/IP); commercial deployment would require a paid Open-Meteo plan or swapping to Google Weather/Elevation APIs.
- Historical `Typical Conditions` values represent prior-year reference weather rather than multi-decade climate averages or live guarantees.
