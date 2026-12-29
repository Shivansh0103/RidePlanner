# Changelog

All notable changes to Ride Planner will be documented in this file.

The project follows an incremental sprint-based development approach.

# [v0.16.0] - Sprint 16 Complete

Release Date: December 2026

## Overview

Sprint 16 delivers **Route Intelligence & Visual Immersion**, enriching RidePlanner with keyless Open-Meteo weather forecasts and historical climate context, road-sampled elevation profiles synced live to the map, a full interactive map overhaul, and ephemeral Google Places photography (including a multi-photo gallery modal) with zero database migrations and zero new production secrets.

### Key Highlights Delivered:
1. **Route Weather Matrix (`IWeatherService` / `OpenMeteoWeatherService`):** Added `GET /api/trips/{tripId}/weather` with automatic Forecast (≤15 days ahead) vs. leap-day-safe prior-year Archive **`Typical Conditions`** routing (>15 days out, omitting `precipitation_probability_max` for ERA5 compatibility) and Historical past-trip lookups. Added deterministic `WeatherHazardClassifier` (`Freezing`, `HeavyRain`, `HighWind`, `SnowOrFog`), WMO condition labels, `sunrise`/`sunset` daylight riding windows, and `>= 75%` sunset-margin warnings.
2. **Road-Sampled Elevation Profile (`IElevationService` / `OpenMeteoElevationService`):** Added `POST /api/trips/{tripId}/elevation` sampling up to 100 points from the existing client `routeService.ts` driving polyline (`downsampleRoutePath`), computing total ascent/descent, peak pass, segment grades, and high-altitude AMS bands (`>3,000 m` Moderate, `>4,000 m` Extreme) via `ElevationProfileCalculator`. Built a custom responsive SVG `ElevationProfileChart` with live hover crosshair synced to a pulsing cursor marker on the Google Map.
3. **Rich Interactive Map Overhaul:** Extended `MapStop` with category, day, and weather metadata; upgraded `StopMarker` with category icons/colors, Start/Finish flags, sequence badges, and selected halos; added day-colored polyline legs (`sliceRouteByLegs`) with scrollable `All Days / Day N · distance · time` filter chips, `Map / Terrain / Satellite` switcher (`MapControlsOverlay`), day-aware camera fitting, and floating `StopInfoPopover` cards.
4. **Ephemeral Ownership-Scoped Google Places Photo Proxy & Gallery (`IPlacePhotoService` / `GooglePlacePhotoService`):** Added `GET /api/places/{placeId}/photos` (metadata list, landscape-first, capped at 6 photos per place) and `GET /api/places/{placeId}/photo?maxWidth=400|640|1000&index=N` with strict trip-owner validation (`404` for non-owned `PlaceId`s, `204` when unavailable), isolated 50 MB size-bounded `PlacePhotoCache`, `PlacePhoto` user-scoped rate limit (`60/min`), URI-encoded `X-Photo-Attribution` headers (CORS-exposed), and ultra-subtle corner attribution text. Built `usePlacePhoto` (StrictMode-safe per-consumer `ObjectURL` lifecycle), `PlacePhotoBanner`, `PlacePhotoThumbnail` (`IntersectionObserver`-safe shimmer until resolved), and `PlacePhotoGalleryDialog` (keyboard `←`/`→`, lazy per-slide loading).
5. **Visual Cards, Itinerary Summaries & Smart Cover Selection:** Integrated `PlacePhotoBanner` on `TripCard`, `HomePage` Featured Spotlight, and `TripDetailsPage` hero header using `selectCoverStopPlaceId` (skipping the departure origin — and final stop on 3+ stop trips — so round trips showcase destinations like Jaipur or Leh). Integrated compact weather, elevation, daylight, and lazy photo thumbnails across `TripStopCard`, `TimelineDay` (day-color badge + daylight chip), `TripStopsListView`, `TripStopsTimelineView`, and Overview Route Timeline.
6. **Architecture Decision Records:** Extracted standalone ADRs [0028](../ADRs/0028-open-meteo-weather-and-elevation-providers.md) (Open-Meteo weather & elevation abstractions) and [0029](../ADRs/0029-ephemeral-ownership-scoped-google-places-photo-proxy.md) (ephemeral ownership-scoped Google Places photo proxy).

---

# [v0.15.0] - Sprint 15 Complete

Release Date: December 2026

## Overview

Sprint 15 introduces the **AI Expedition Copilot & Structured Expedition Generation**, turning natural-language expedition requests into validated, editable, server-verified `ExpeditionDraft` blueprints before explicit rider approval creates a normal RidePlanner trip. Guided by the core invariant **AI interprets intent; RidePlanner owns truth**, the feature pairs a provider-agnostic Gemini Interactions API integration with authoritative server-side Google Places resolution, deterministic route/fuel calculations, race-safe idempotent persistence, and resilient React UI recovery.

### Key Highlights Delivered:
1. **Versioned Contract & Ephemeral Draft Lifecycle (`ExpeditionDraft` v1.0):** Defined `ExpeditionDraftDto` (`schemaVersion`, `draftId`, `revision`, metadata, stops, accommodations, non-fuel budget allocations, checklist, `warnings`, `resolutionStatus`, and `fuelContext`). Drafts remain client-held in React state and `sessionStorage` (`rideplanner_copilot_session_v1`) with zero unapproved DB writes until explicit approval.
2. **Provider-Agnostic AI & Gemini Interactions API:** Introduced `IExpeditionDraftGenerator` in Application and `GeminiExpeditionDraftGenerator` in Infrastructure targeting `/v1beta/interactions` with strict JSON Schema payloads, token/stop/duration caps, `Retry-After` + bounded exponential backoff with jitter (max 2 retries on `429`/`503`/transient failures), single schema-correction retry, separate per-attempt/total deadlines, and privacy-safe telemetry (zero keys or raw prompts logged).
3. **Authoritative Server-Side Google Places & Routes Ownership:** Implemented `IPlaceResolutionService` (`GooglePlacesResolutionService` via Places API (New) with minimal field masks and `IMemoryCache` caching) to return `Resolved`, `Ambiguous` (up to 3 candidate chips), or `Unresolved` statuses alongside partial-failure support. Implemented `IRouteDistanceService` (`GoogleRoutesDistanceService`) and `FuelContextCalculator` (`TripBudget.CalculateFuelEstimate`), falling back cleanly to `PendingRoute` when route distance or vehicle mileage is unavailable while keeping AI non-fuel estimates strictly separated.
4. **Explicit Approval Gate & Race-Safe Idempotency:** Added `Trip.ApprovalIdempotencyKey` with a filtered PostgreSQL unique index on `(OwnerUserId, ApprovalIdempotencyKey)`. `ApproveExpeditionDraftCommandHandler` re-validates every submitted field, re-verifies every stop against Google Places (`VerifyPlaceByIdAsync`), recomputes deterministic route distance and fuel from the final approved itinerary, atomically creates the `Trip`, stops, accommodations, budget estimates, and checklists inside `ICopilotTripPersistence`, and recovers safely from concurrent `23505` unique-constraint races.
5. **RFC 7807 Error Handling, User-Scoped Rate Limits & Graceful Optionality:** Mapped `422` (`CopilotInvalidOutputException`), `429` (`CopilotRateLimitException` + `Retry-After`), `503` (`CopilotUnavailableException`), and `504` (`CopilotTimeoutException`) in `ExceptionHandlingMiddleware`; added `CopilotGenerate`, `CopilotRefine`, and `CopilotDiscuss` policies partitioned per authenticated `UserId`; configured `gemini-3.5-flash-lite` primary + automatic `gemini-3.6-flash` / `gemini-3.5-flash-lite` `503`/`429` failover with `thinking_level: "low"` and fail-fast `Retry-After` handling; and skipped `Copilot` / `GoogleMapsServer` in `ProductionConfigurationValidator` so missing AI keys never block app startup.
6. **Frontend Copilot Workspace & Recovery UX:** Built `features/copilot/` with Zod validation schemas, timeout-scoped Axios calls (`65s` generate/refine, `45s` discuss, `25s` approve/apply-edits without altering default `15s` `apiClient`), `CopilotPromptPanel`, indicative `CopilotLoadingStepper` with cancel support, inline `CopilotDraftReview` (`PlaceAutocomplete` stop resolution, metadata/stop/budget editing, conversational refinement, synchronous double-submit lock), logout/session cleanup in `AuthProvider`, and `"Plan with AI"` entry points on `LandingPage`, `HomePage`, and `TripsPage` while keeping `/trips/new` manual planning first-class.
7. **Global & Trip-Aware Advisory Plan Chat + Explicit Chat Edit Approval (`POST /api/copilot/discuss`, `POST /api/copilot/trips/{tripId}/apply-edits`):** Added `IExpeditionPlanAdvisor` (`DiscussExpeditionPlanCommand` with strict owner-scoped `TripId` loading), `<CopilotAdvisoryChat />` on `/copilot`, and a persistent `<GlobalCopilotDrawer />` in `MainLayout` so riders can discuss saved trips on `/trips/:id` and `/trips/:id/edit`, review AI-proposed edits (`ProposedTripEdits` with position-aware server-resolved Google Places stop insertions via `InsertAfterDisplayOrder`, stop reordering via `ReorderedStops`, `StopsToUpdate`/`StopsToRemove` with destructive linked-stay warnings, `AccommodationsToAdd`, non-fuel budget additions/updates/removals, checklist additions/removals, and metadata changes), approve subsets via per-item checkboxes (`ProposedEditsCard`), and refresh Trip Cockpit queries live without unapproved DB mutations.
8. **Sprint 15 Final Polish & Resilience:** Added singleton `GeminiModelCooldownTracker` (in-memory circuit breaker deprioritizing models after repeated `503`/`429`/timeout failures), post-edit authoritative route-distance recomputation with a 1-click **Open Budget & Costs** fuel refresh banner, a **Refresh Fuel (Resync)** button on `BudgetSummaryCards` and `CategoryBreakdown`, tightened generation/advisory system prompts (specific `searchQuery` formatting, round-trip loop guidance, exact `AccommodationType` enum), and offline fixture coverage in `CopilotPromptEvalTests`.

---

# [v0.14.5] - Sprint 14.5 Complete

Release Date: September 2026

## Overview

Sprint 14.5 addresses critical production gaps and user experience friction identified during the comprehensive post-Sprint 14 cloud deployment audit. It stabilizes Google OAuth across reverse-proxy boundaries, introduces a public landing page for new visitors, provides a high-contrast multi-theme system (Dark/Light/System) for daytime riding, configures production Google Maps keys, and hardens database connection resiliency for serverless PostgreSQL.

### Key Highlights Delivered (All 11 Audit Findings Addressed):
1. **[AUDIT-01] Google OAuth Production Stabilization:** Resolved Google Error 401 (`invalid_client`) by externalizing production OAuth secrets in Google Secret Manager / Cloud Run; resolved reverse-proxy redirect mismatch by enabling `ForwardedHeaders.XForwardedHost` in ASP.NET Core; routed callback through Vercel edge proxy via `options.CallbackPath = "/api/signin-google"`; registered production redirect URIs in Google Cloud Console.
2. **[AUDIT-02] Public Unauthenticated Landing Page:** Created high-impact public discovery page at `/` with hero banner, 4-pillar Bento feature overview (Cockpit, 6-Category Readiness, Fuel Range Calculator, Lodging & Documents Hub), and Sign In / Register CTAs. Updated routing so authenticated riders access their dashboard while prospective users discover the platform without an immediate login wall.
3. **[AUDIT-03] Multi-Theme System (Dark / Light / System):** Implemented `ThemeModeProvider` with `localStorage` persistence and OS `prefers-color-scheme` listener. Created Obsidian Light theme (clean slate canvas `#f8fafc`, titanium cards `#ffffff`, high-contrast text `#0f172a`) to eliminate glare for outdoor riders; refactored hardcoded layout dark colors to semantic theme tokens; added theme switcher to user menu and Rider Settings.
4. **[AUDIT-04] Google Maps Production Key Configuration:** Configured `VITE_GOOGLE_MAPS_API_KEY` and `VITE_GOOGLE_MAPS_MAP_ID` in Vercel project environment variables (Production & Preview), restricted by HTTP referrer (`https://ride-planner-sand.vercel.app/*`) and API scope in Google Cloud Console, eliminating the missing key fallback alert.
5. **[AUDIT-05] Serverless Database Connection Resiliency:** Added Npgsql `EnableRetryOnFailure()` in EF Core options to gracefully handle transient network drops during Neon PostgreSQL compute auto-suspend and resume transitions.
6. **[AUDIT-06] Dual Production Transactional Email Architecture (Gmail SMTP & Resend):** Implemented a provider-agnostic transactional email architecture (`IEmailSender`) supporting both Google/Gmail SMTP (`SmtpEmailSender`) and Resend REST API (`ResendEmailSender`), styled with a responsive Obsidian dark HTML password reset template. Configured Gmail SMTP (port 587, STARTTLS, App Password) as the active production provider for immediate ₹0-cost delivery to any recipient worldwide without requiring custom domain DNS verification. Preserved the native Resend REST API implementation as a selectable alternative ready for instant cutover once a dedicated custom domain is acquired. Hardened `SmtpEmailSender` with a mockable `ISmtpClientFactory` transport abstraction; enforced fail-fast startup validation in `ProductionConfigurationValidator`; and isolated local/CI testing with `DevelopmentEmailSender`.
7. **[AUDIT-07] Public Health Check Route Mapping (Skipped):** Evaluated and skipped; native `/health` and `/ready` checks already exist directly on Cloud Run and are probed by automated CI/CD smoke tests and cloud health monitoring. Exposing an `/api/health` alias via Vercel is unnecessary.
8. **[AUDIT-08] Session Logout LocalStorage Cleanup:** Guaranteed removal of `last_active_trip_id` from `localStorage` upon logout to prevent cross-account query errors on shared browsers.
9. **[AUDIT-09] Actionable ErrorState Recovery:** Upgraded `ErrorState.tsx` to a structured card component with retry callbacks and direct navigation back to expeditions.
10. **[AUDIT-10] Auth Endpoint Rate Limiting:** Applied rate limiting policies to `POST /api/auth/refresh` and `GET /api/auth/external/google/start` to defend against abuse.
11. **[AUDIT-11] Vitest Windows Compatibility:** Configured `pool: 'threads'` in `vite.config.ts` to eliminate worker timeout errors during local test execution on Windows.
12. **[AUDIT-12] Security Headers Hardening:** Enabled HSTS and attached defensive HTTP response headers (`nosniff`, `DENY`).

---

# [v0.14.0] - Sprint 14 Complete

Release Date: September 2026

## Overview

Sprint 14 delivered **Production Readiness & First Cloud Deployment**, transitioning RidePlanner from a locally run multi-tenant application to a publicly deployed, secure, containerized cloud application. The application is live over HTTPS with a Vercel-hosted React frontend, a Google Cloud Run .NET 10 API, and a managed Neon PostgreSQL database.

### Key Highlights Delivered:
1. **Production Hosting Topology & Same-Origin Rewrite Proxy:** Deployed frontend on Vercel edge CDN and backend container on Google Cloud Run (`asia-southeast1`) with Neon managed PostgreSQL (`ap-southeast-1`). Implemented `/api/*` rewrites in `frontend/vercel.json` to proxy API requests to Cloud Run, preserving a same-origin browser topology for the Sprint 13 HttpOnly refresh-cookie flow without third-party cookie complications.
2. **Backend Hardening & Proxy Awareness:** Configured ASP.NET Core `ForwardedHeaders` (`XForwardedFor | XForwardedProto`) with cleared known proxies/networks for reverse-proxy compatibility; updated rate-limiting `ResolveClientIp` to respect true client IPs behind Cloud Run; ensured correct HTTPS detection and URL generation.
3. **Persistent ASP.NET Core Data Protection:** Implemented PostgreSQL-backed key ring persistence (`PersistKeysToDbContext<RidePlannerDbContext>()`), storing keys in the `DataProtectionKeys` table to guarantee that authentication tokens, Google OAuth linking tickets, and encrypted cookies survive container restarts and redeployments.
4. **Controlled Startup Migrations & Configuration Validation:** Implemented controlled startup database migrations via `RUN_MIGRATIONS_ON_STARTUP=true`, applying all 20 EF Core migrations safely to Neon PostgreSQL on startup. Implemented `ProductionConfigurationValidator.Validate()` to enforce fail-fast termination if required secrets are missing or default development placeholders are detected.
5. **Native Cloud Run Health Checks:** Configured native ASP.NET Core `/health` (liveness: in-memory "self" check) and `/ready` (readiness: Neon PostgreSQL connectivity test with 5s timeout), configured with `AllowAnonymous()`, `DisableRateLimiting()`, and structured JSON responses. Avoided Cloud Run reserved z-suffix path conflicts (`/healthz`, `/readyz`).
6. **Containerization & Local Compose:** Authored multi-stage `backend/Dockerfile` with .NET 10 SDK build and hardened non-root runtime (`USER $APP_UID`) on port 8080. Added `.dockerignore` and `backend/compose.yaml` providing a reproducible local PostgreSQL 17 + API development environment.
7. **Comprehensive CI Validation:** GitHub Actions workflows (`backend-ci.yml` and `frontend-ci.yml`) validating all PRs with dependency caching (NuGet and npm), compiling in Release mode, running 247 backend tests hermetically, running frontend lint, Vite build, and 91 Vitest tests, and verifying local Docker image builds without cloud credentials.
8. **Automated Zero-Downtime CD with Smoke-Tested Traffic Migration:** On pushes to `main`, authenticated via Google Cloud Workload Identity Federation (WIF) using short-lived OIDC tokens (zero static secrets); published immutable Git SHA images to Google Artifact Registry; deployed new revisions with 0% traffic tagged with `sha-${SHORT_SHA}`; executed automated `jq`-based smoke tests against `/health` and `/ready`; and migrated 100% traffic only after both probes passed.
9. **Artifact Registry Retention Policy:** Configured automated cleanup policy retaining the 10 most recent container images in Artifact Registry to bound storage usage while preserving a rollback window.
10. **Instant Revision Rollback & Operational Verification:** Manually exercised and verified Cloud Run traffic rollback via `gcloud run services update-traffic` and restored traffic to the active revision. Verified end-to-end user registration, login, dual-token refresh rotation, trip management, and multi-tenant isolation in production.

---

# [v0.13.0] - Sprint 13 Complete

Release Date: September 2026

## Overview

Sprint 13 delivered **Authentication, User-Owned Workspaces, Multi-Tenancy & Rider Profiles**, converting RidePlanner from an anonymous local development application into a secure, user-owned multi-tenant adventure platform. Every trip, waypoint, accommodation, expense, document, checklist, and memory is strictly owned and isolated per authenticated user, while preserving the full Obsidian Velocity cockpit experience.

### Key Highlights Delivered:
1. **Identity & Persistence Foundation:** ASP.NET Core Identity with Guid keys; `ApplicationUser` in Infrastructure; `UserProfile` entity; atomic registration transactions; database migrations (`AddIdentityFoundation`, `AddUserProfileTableAndBackfill`); zero Identity framework leakage into Domain POCOs.
2. **Dual-Token Session Strategy:** In-memory short-lived JWT access tokens (15m) + rotating HttpOnly refresh cookies (7d) scoped to `Path=/api/auth`; SHA-256 token hashing at rest; backend session family tracking with active reuse detection and family revocation (`RefreshTokenService`).
3. **Trip Aggregate Ownership & Multi-Tenancy Isolation:** Required `Trip.OwnerUserId` foreign key; owner-scoped repository queries (`GetTripForOwnerAsync`); `[Authorize]` attributes protecting all trip controllers; cross-user access returns `404 Not Found` to prevent resource existence disclosure.
4. **User Profile & Travel Preferences:** Domain `UserProfile` entity; custom currency (`INR`, `USD`, `EUR`, `GBP`), distance units (`Kilometers`, `Miles`), and default vehicle profile (`DefaultVehicleName`, `DefaultTankCapacityLitres`, `DefaultFuelEfficiencyKmPerLitre`); seamless integration into new trip defaults and fuel calculation dialogs; `SettingsPage.tsx` and `ProfileSettingsForm.tsx`.
5. **Password Reset Workflow:** Secure password recovery CQRS pipeline (`POST /api/auth/forgot-password`, `POST /api/auth/reset-password`); non-enumerating generic responses for unknown accounts; `IEmailSender` notification abstraction; user GUID + reset token validation; automatic session revocation upon password reset; `ForgotPasswordPage.tsx` and `ResetPasswordPage.tsx`.
6. **Google Sign-In & Proof-of-Control Account Linking:** Google OpenID Connect integration via `AddGoogle`; atomic account creation for new external users; strict anti-takeover policy (zero automatic linking by email); proof-of-control password prompt before `AddLoginAsync`; protected, anti-replay link ticket (`IDataProtectionProvider`, 10m expiry); zero tokens in URL query strings (bootstrapped via HttpOnly cookie and `/refresh`); `GoogleSignInButton.tsx`, `AuthCallbackPage.tsx`, `LinkAccountPage.tsx`.
7. **Authentication Rate Limiting (Sprint 13.1):** Built-in ASP.NET Core rate limiting middleware; 5 independent fixed-window policies (`LoginRateLimit`, `RegisterRateLimit`, `ForgotPasswordRateLimit`, `ResetPasswordRateLimit`, `ExternalLinkRateLimit`); Client IP partitioning; immediate rejection (`QueueLimit = 0`); RFC 7807 429 response with `Retry-After` header; test environment isolation via `X-Test-Client-IP`.
8. **Decoupled Dual-Client Frontend Architecture:** Directed Acyclic Graph (Level 0 `rawClient` ➔ Level 1 `refreshTransport` ➔ Level 2 `refreshManager` ➔ Level 3 `apiClient`); eliminates circular interceptor dependencies; singleton promise coordinator deduplicates concurrent 401s; in-memory `tokenStore` closure; discriminated union `AuthState` (`bootstrapping | authenticated | unauthenticated`); `AuthBootSplash.tsx`; route guards with deep-link preservation; dynamic `UserMenu.tsx` with live telemetry indicator; guaranteed cache purge (`queryClient.clear()`) on session termination.
9. **Testing & Quality Assurance:** Comprehensive test coverage with **206 backend tests** passing (76 Domain, 59 Application, 71 API Integration) and **91 frontend Vitest tests** passing across 17 test suites; production bundle verified.

---

# [v0.12.0] - Sprint 12 Complete

Release Date: August 2026

## Overview

Sprint 12 delivered the complete **Obsidian Velocity UI/UX Overhaul & Telemetry Redesign**, converting the entire RidePlanner web platform into a cutting-edge dark cockpit adventure interface inspired by Google Stitch designs, backed by 100% resilient React 19 / TypeScript / MUI architecture and verified against live backend APIs.

### Key Highlights Delivered:
1. **Design Tokens & Theme Foundation:** Deep Obsidian canvas (`#121416`, `#1a1a1e`), glassmorphic translucent panels (`rgba(31, 31, 36, 0.75)`), Electric Indigo (`#6366f1`) and Acid Green (`#bef264`) telemetry highlights, Outfit and JetBrains Mono typography.
2. **Dashboard & Trips Hub:** Bento metrics grid, high-contrast status chips, dynamic lifecycle sorting, and interactive elevation & route tags.
3. **Overview Command Center & Readiness Health:** 6-category readiness dial with instant issue navigation, sticky action header with trip lifecycle triggers (`Start Expedition`, `Complete Trip`).
4. **Waypoints & Smart Stop Roles:** Side-by-side sticky map viewport, multi-role categorizer (`Waypoint`, `Fuel / Pitstop`, `Scenic Overlook`, `Meal / Food`, `Night Stay / Camp`), and interactive drag reordering.
5. **Lodging Matrix & Booking Dossier:** Responsive 3-column accommodation bento cards with uniform height and rich detail modal.
6. **Financial Telemetry & Master-Detail Explorer:** 4-card telemetry HUD (Ceiling, Planned Estimates with Unallocated buffer, Spent, Runway), variance status pills, and 2-pane Category Explorer (Navigator + Estimates ledger).
7. **Preparation Checklist & Smart Presets:** 3-column category bento grid, 1-click tailored suggestions (`Govt ID`, `Toolkit`, `Riding Gear`), and fixed item persistence.
8. **Permits & Identity Documents:** Uniform document pass cards with type badges and 1-click clipboard copy.
9. **Emergency ICE & Safety Network:** Strict phone number regex validation, glowing primary ICE badges, and instant `CALL NOW` action.
10. **Debrief Summary & Memories Journal:** Printable expedition report and journal highlight cards with clean input label docking.

---

# [v0.11.0] - Sprint 11 Complete

Release Date: August 2026

## Overview

Sprint 11 delivered **Frontend Architecture Hardening & UX Resilience**, establishing robust React Query cache invalidation policies, standardized Zod validation schemas across all forms, accessible component primitives, and resilient error/loading states.

---

# [v0.10.0] - Sprint 10 Complete

Release Date: August 2026

## Overview

Sprint 10 delivered **Backend Architecture Hardening & Performance Optimizations**, establishing MediatR pipeline behaviors (FluentValidation, logging, performance monitoring), EF Core query optimizations with split queries and read-only no-tracking, and domain invariant protections.

---

# [v0.9.0] - Sprint 9 Complete

Release Date: August 2026

## Overview

Sprint 9 delivered **Core Trip Polish, Readiness & Trip Lifecycle Experience**, evolving RidePlanner from a planning tool into a complete trip companion spanning preparation, travel, trip completion, and post-ride memory logging.

Key capabilities delivered include Persisted Trip Lifecycle (`Planning` ➔ `Active` ➔ `Completed`), Started/Completed actual timestamps, Checklist Required vs Optional classification, Travel Documents registry with 30-day expiry warnings, Emergency Contacts registry with primary contact toggle, Derived 6-Category Trip Readiness Health Score, Printable Post-Ride Trip Summary Report, and Trip Memories & Journal log with odometer readings.

---

## Added

### Trip Lifecycle Management (`RidePlanner.Domain.Entities.Trip`)
- Extended `Trip` entity with `TripStatus` enum (`Planning = 1`, `Active = 2`, `Completed = 3`).
- Added nullable actual lifecycle timestamps: `StartedAt` and `CompletedAt`.
- Domain methods: `Start()`, `Complete()`, and `AutoActivate()` (transitions status to `Active` when `StartDate <= currentDate` without fabricating `StartedAt`).
- Endpoints: `POST /api/trips/{id}/start` and `POST /api/trips/{id}/complete`.
- UI action buttons on `TripDetailsPage.tsx` with status badges and optimistic query invalidation.

### Preparation Checklist Required / Optional Classification (`features/checklist`)
- Added `IsRequired` boolean flag to `ChecklistItem` entity and constructor overload.
- Updated EF property configuration `ChecklistItemConfiguration.cs` and migration `20260815053039_AddChecklistItemIsRequired.cs`.
- UI filter chips and visual badges (`Required` vs `Optional`) in `ChecklistSection.tsx`.

### Travel Documents Registry (`RidePlanner.Domain.Entities.TripDocument`)
- `TripDocument` entity supporting 8 category tags (`Driving License`, `Vehicle RC`, `Insurance`, `PUC`, `Permit`, `Booking Confirmation`, `ID Proof`, `Other`), document numbers, expiry dates, external file URLs, and notes.
- Derived 30-day expiration warnings (`IsExpiringSoon` for `ExpiryDate <= UtcNow + 30d` and `IsExpired`).
- EF mapping `TripDocumentConfiguration.cs` and migration `20260815061611_AddTripDocumentsTable.cs`.
- `TripDocumentsController.cs` REST API endpoints (`GET`, `POST`, `PUT`, `DELETE`).
- Frontend `documents` feature module (`DocumentsSection.tsx`, `DocumentCard.tsx`, `AddEditDocumentDialog.tsx`) with tab integration.

### Emergency Contacts Registry (`RidePlanner.Domain.Entities.EmergencyContact`)
- `EmergencyContact` entity (`Name`, `Relationship`, `Phone`, `AlternatePhone`, `Email`, `IsPrimary`).
- Single-primary contact enforcement logic (marking a contact primary clears primary flag from existing contacts).
- EF mapping `EmergencyContactConfiguration.cs` and migration `20260815065713_AddEmergencyContactsTable.cs`.
- `EmergencyContactsController.cs` REST API endpoints.
- Frontend `contacts` feature module (`EmergencyContactsSection.tsx`, `ContactCard.tsx`, `AddEditContactDialog.tsx`) with tab integration.

### Derived Pre-Ride Trip Readiness Score (`features/readiness`)
- Zero-persisted-redundancy `TripReadiness` value object and `GetTripReadinessQueryHandler` evaluating 6 domain categories:
  1. *Required Checklist* (blocking)
  2. *Required Documents* (blocking)
  3. *Journey Plan* (blocking, requires route OR itinerary stops)
  4. *Accommodation Stays* (informational)
  5. *Emergency Contacts* (informational)
  6. *Budget Target* (informational)
- REST `TripReadinessController.cs` under `/api/trips/{tripId}/readiness`.
- `ReadinessWidget.tsx` hero card on Overview Command Center and itemized `ReadinessSection.tsx` with quick-navigation links.

### Post-Ride Trip Summary & Printable Report (`features/summary`)
- Derived `TripSummary` value object and `GetTripSummaryQueryHandler` calculating trip duration, budget target vs actual spend variance, stay statistics, and packing completion rate.
- REST `TripSummaryController.cs` under `/api/trips/{tripId}/summary`.
- `TripSummarySection.tsx` dashboard cards with browser-native printable summary report generator.

### Trip Memories & Journal Log (`features/memories`)
- `TripMemory` entity supporting title, journal content, photo URLs, odometer readings (`OdometerReadingKm`), memory date, and timestamps.
- EF mapping `TripMemoryConfiguration.cs` and migration `20260815080049_AddTripMemoriesTable.cs`.
- REST `TripMemoriesController.cs` under `/api/trips/{tripId}/memories`.
- Frontend `memories` feature module (`MemoriesSection.tsx`, `MemoryCard.tsx`, `AddEditMemoryDialog.tsx`) with tab integration.

---

# [v0.8.0] - Sprint 8 Complete

Release Date: August 2026

## Overview

Sprint 8 delivered **Actual Expense Tracking & Budget vs Actual Analysis**, enabling riders to log real cash, UPI, and card transactions incurred for a trip, and compare them against their planned budget estimates (`BudgetEstimate`) and target budget (`TargetBudget`).

---

# [v0.7.0] - Sprint 7 Complete

Release Date: August 2026

## Overview

Sprint 7 delivered **Accommodation & Stay Planning**, introducing accommodation as a first-class planning concept while integrating it naturally with existing Itinerary, Map, Budget, and Overview Dashboard features.

---

# [v0.6.0] - Sprint 6 Complete

Release Date: August 2026

---

# [v0.2.0] - Sprint 2 Complete

Release Date: July 2026

---

# [v0.1.0] - Sprint 1 Complete

Release Date: July 2026
