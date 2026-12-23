# Sprint 15 — AI Expedition Copilot & Structured Expedition Generation

**Status:** Complete  
**Sprint:** 15  
**Version Target:** v0.15.0  
**Theme:** Natural-language expedition drafting, authoritative server-side Google Places & Routes resolution, deterministic RidePlanner truth, resilient Gemini Interactions API integration, and explicit-approval trip creation  
**Prerequisites:** [Sprint 14.5 — Production Polish, Public Landing, Theme System & OAuth Hardening](./Sprint14.5-Production-Polish-Public-Landing-OAuth-Hardening.md)  

---

## 1. Sprint Goal

Eliminate first-time onboarding friction by introducing an **AI Expedition Copilot** that turns a rider's natural-language road-trip intent into a validated, editable RidePlanner expedition:

```text
Natural-Language Prompt
        ↓
Backend AI Structured Generation (`ExpeditionDraft` v1)
        ↓
Authoritative Server-Side Google Places & Routes Resolution + Domain Validation
        ↓
Interactive User Review, Manual Editing & Conversational Refinement
        ↓
Explicit User Approval ("Approve & Create Expedition")
        ↓
Authoritative Location Verification + Route/Fuel Recomputation + Idempotent Atomic Persistence
```

> **Core Architectural Principle:** **AI interprets intent; RidePlanner owns truth.**  
> The AI model acts strictly as a stateless proposal generator. It never creates an approved `Trip`, never writes directly to PostgreSQL, and is never trusted for authoritative `PlaceId`s, addresses, coordinates, route distances, fuel costs, or domain invariants.

---

## 2. Why This Sprint Matters & Lessons from Prior Experiments

### 2.1 The Onboarding Friction Gap (Verified Baseline v0.14.5)
Across Sprints 1–14.5, RidePlanner established a complete, multi-tenant road-trip cockpit:
- **Public & Authenticated Entry:** Unauthenticated visitors land on [LandingPage.tsx](../../frontend/src/shared/pages/LandingPage.tsx); authenticated riders manage trips from [HomePage.tsx](../../frontend/src/shared/pages/HomePage.tsx) and [TripsPage.tsx](../../frontend/src/features/trips/pages/TripsPage.tsx).
- **Manual Creation:** Riders currently initialize trips via [CreateTripDialog.tsx](../../frontend/src/features/trips/components/CreateTripDialog.tsx) or [CreateTripPage.tsx](../../frontend/src/features/trips/pages/CreateTripPage.tsx) (`POST /api/trips`), then manually add stops, accommodations, budget estimates, fuel calculations, and checklist items inside [TripDetailsPage.tsx](../../frontend/src/features/trips/pages/TripDetailsPage.tsx).
- **The Problem:** Real-user testing after Sprint 14.5 showed that while the post-creation cockpit is intuitive, starting from an empty form requires high upfront cognitive effort. Riders naturally want to describe an idea—*"5-day motorcycle trip from Delhi to Ladakh in June on a Himalayan 450, budget homestays, under ₹25,000"*—and start with a concrete, editable plan.

### 2.2 Empirical Insights from Prior Gemini Flash Experiments
Prior manual experiments conducted against **Gemini Flash** surfaced two crucial engineering realities that shape Sprint 15:
1. **Structured JSON Generation Is Viable:** Gemini Flash reliably produces valid, schema-constrained JSON expedition blueprints when prompted with strict JSON output constraints.
2. **HTTP 503 High-Demand Failures Occur in Real Usage:** Transient `503 Service Unavailable` responses during peak demand were directly observed during experimentation. Because external LLM endpoints—especially free-tier or shared-capacity endpoints—experience bursty unavailability and rate limits:
   - AI calls **must** enforce bounded retries with `Retry-After` respect, exponential backoff + jitter, and strict per-attempt/total deadlines.
   - The UI **must** preserve the user's prompt and draft across failures and refreshes, offering immediate retry and 1-click fallback to manual trip creation.
   - AI credentials and availability **must remain optional** so outages, missing keys, or free-tier quota limits never block application startup or degrade RidePlanner's core manual workflows.

---

## 3. Existing Baseline vs. Proposed Sprint 15 Work

To keep implementation boundaries unambiguous, the table below separates **verified existing capabilities (v0.14.5)** from **proposed Sprint 15 additions**:

| Capability Area | Existing Baseline (Verified in Repo v0.14.5) | Proposed Sprint 15 Addition |
|---|---|---|
| **AI / LLM Integration** | None. Zero AI interfaces, providers, prompts, or SDKs exist in `backend/` or `frontend/src/`. | Application abstraction (`IExpeditionDraftGenerator`) + Infrastructure `GeminiExpeditionDraftGenerator` using the Gemini Interactions API. |
| **Trip Persistence** | `CreateTripCommandHandler` creates `Trip`, calls `InitializeBudget()` & `InitializeDefaultChecklist()`, and persists via `IUnitOfWork`. | `ApproveExpeditionDraftCommandHandler` re-validates untrusted client draft, verifies all locations against Google Places, recomputes route/fuel, and atomically creates `Trip`, `TripStop`s, `Accommodation`s, `TripBudget`/`BudgetEstimate`s, and `Checklist`s. |
| **Google Places & Routes** | Browser-only via Google Maps JS SDK ([placesService.ts](../../frontend/src/shared/maps/services/placesService.ts), [routeService.ts](../../frontend/src/shared/maps/services/routeService.ts)) using referrer-restricted `VITE_GOOGLE_MAPS_API_KEY`. | Server-side `IPlaceResolutionService` and `IRouteDistanceService` using a separate **server-side API-restricted key** on the existing billing-linked GCP project. Client `PlaceAutocomplete` reused to fix ambiguous/unresolved draft stops. |
| **Fuel & Budget Math** | `TripBudget.CalculateFuelEstimate(routeDistanceKm, vehicleMileage, fuelPricePerLiter)` in Domain + `UserProfile` vehicle defaults. | Reuse `TripBudget.CalculateFuelEstimate` and `UserProfile` defaults for deterministic fuel context; keep fuel explicitly pending when route distance is unavailable; keep AI suggestions strictly limited to non-fuel allocations. |
| **Error Handling** | [ExceptionHandlingMiddleware.cs](../../backend/RidePlanner/RidePlanner.Api/Middleware/ExceptionHandlingMiddleware.cs) maps `NotFound` (404), `Conflict` (409), `Unauthorized` (401), `Validation` (400), `Domain` (400), and `500` to RFC 7807 `ProblemDetails`. | Add explicit mappings for Copilot/upstream failures: `422` (invalid AI schema / unverified locations), `429` (rate limit/quota), `503` (provider unavailable/disabled), `504` (timeout). |
| **Rate Limiting** | [RateLimitingExtensions.cs](../../backend/RidePlanner/RidePlanner.Api/Common/RateLimitingExtensions.cs) defines IP-partitioned fixed-window policies for Auth endpoints only (`RateLimitPolicies`). | Add user-partitioned (`OwnerUserId`) fixed-window policies for `POST /api/copilot/drafts/generate` and `/refine`. |
| **Frontend Transport** | `apiClient` in [axios.ts](../../frontend/src/api/axios.ts) enforces a global `15000ms` timeout and `normalizeApiError`. | Keep global `15000ms` timeout unchanged; pass per-request longer timeout overrides exclusively on Copilot endpoints. |
| **Startup Validation** | [ProductionConfigurationValidator.cs](../../backend/RidePlanner/RidePlanner.Api/Common/ProductionConfigurationValidator.cs) fails fast on missing DB, JWT, Google OAuth, CORS, FrontendBaseUrl, and Email config. | AI & server Places/Routes config are **not** mandatory at startup; missing AI config disables Copilot gracefully with clear status/telemetry. |

---

## 4. Mandatory Architectural Decisions & Scope Boundaries

### 4.1 Five Non-Negotiable Architectural Rules
1. **Provider Abstraction in Application; Gemini Only in Infrastructure:**
   - `RidePlanner.Application` defines provider-independent interfaces (e.g., `IExpeditionDraftGenerator`) and normalized DTOs.
   - `RidePlanner.Infrastructure` implements `GeminiExpeditionDraftGenerator` targeting the **Gemini Interactions API** (matching prior experiments). Only Gemini is implemented in Sprint 15; no multi-provider router or speculative adapter sprawl.
2. **Client-Held Ephemeral Drafts (`React State` + `sessionStorage`); Untrusted Until Approval:**
   - Drafts are generated by the backend and returned directly to the client; **no database draft table, distributed cache, or cryptographic draft signing** is introduced.
   - React state holds the active draft, backed by `sessionStorage` for refresh/failure recovery.
   - Refinement sends `{ currentDraft, instruction }`; approval sends the final user-edited `ExpeditionDraft`.
   - The backend treats the submitted approval payload as **completely untrusted**: every field, bound, date, enum, relationship, resolved location, route distance, and fuel field is re-validated or recomputed on the server, and approval is **idempotent**.
3. **Server-Side Google Places Authority (Including Approval-Time Verification):**
   - AI outputs only intent fields for locations: `name`, `searchQuery`, `approximateLocation`, `category`, `notes`, and `dayNumber` / `sequence`.
   - The backend resolves candidate locations via a separate **server-side, API-restricted Google Maps key** on RidePlanner's existing billing-linked GCP project.
   - AI-supplied `PlaceId`s, formatted addresses, or coordinates (if ever emitted) are stripped/ignored—never persisted as authoritative.
   - Ambiguous or unresolved places are explicitly flagged on the draft (`ResolutionStatus`), supporting partial failures during generation/refinement and interactive resolution in the review UI.
   - **Approval-Time Verification:** Non-empty addresses and valid coordinate ranges alone are **insufficient**. Before persistence, `Approve` must verify every submitted stop location against authoritative Google Places data (re-resolving or verifying `PlaceId`, `FormattedAddress`, and coordinates server-side) and never trust client-submitted location fields.
4. **RidePlanner-Owned Route Distance & Fuel Calculation:**
   - Never trust AI-generated or client-submitted route distances or fuel estimates.
   - Deterministic fuel estimates are calculated solely by RidePlanner's existing domain logic (`TripBudget.CalculateFuelEstimate`) using authoritative route distance + rider vehicle efficiency (`UserProfile.DefaultFuelEfficiencyKmPerLitre` or user-supplied mileage) + fuel price.
   - When authoritative route distance is unavailable (e.g., `<2` verified stops or Google Routes API unavailability), `FuelContext` remains explicitly **pending** (`PendingRoute`)—never populated with AI or client guesses.
   - At `Approve`, authoritative route distance and fuel are recomputed from the **final approved itinerary** (or deferred cleanly to the cockpit's existing [routeService.ts](../../frontend/src/shared/maps/services/routeService.ts) + `FuelCalculatorDialog` if the server route call fails).
   - AI may suggest non-fuel budget allocations (`Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`), kept structurally separate from deterministic fuel.
5. **AI Is Optional & Non-Blocking (No Paid AI Billing Prerequisite):**
   - The project already has a Google Cloud Platform account with billing linked, so **Google Places API (New)** and **Google Routes API** can run on the existing GCP project (subject to API enablement, key restrictions, quotas, budget alerts, and pricing verification—no separate billing account is required).
   - **The paid-billing restriction applies specifically to the AI provider / Gemini usage:** Sprint 15 must **not** require enabling paid AI billing or incur unexpected AI costs, and must **not** assume Gemini model/API free-tier availability without verification.
   - Missing AI credentials must **never** prevent startup in any environment; outages or free-tier quota limits gracefully disable/degrade Copilot while manual trip creation remains first-class.

### 4.2 Scope Boundaries

#### In Scope (Core & Supporting)
- **Core Capabilities:**
  - Natural-language expedition prompt → structured, schema-validated `ExpeditionDraft`.
  - Server-side Google Places resolution with partial-failure flagging and approval-time verification.
  - Interactive draft review & manual editing (metadata, stops, unresolved/ambiguous-place resolution via `PlaceAutocomplete`, accommodations, non-fuel budget allocations, checklist items).
  - Explicit approval gate converting a verified draft into persisted RidePlanner domain aggregates.
  - Deterministic route distance and fuel calculation separated from AI non-fuel allocations.
- **Supporting Capabilities:**
  - Conversational draft refinement (`POST /api/copilot/drafts/refine`) — *note: `generate → review → approve` must function completely independently even if the user never refines*.
  - Ephemeral Advisory Plan Chat & Explicit Saved-Trip Edit Approval (`POST /api/copilot/discuss` and `POST /api/copilot/trips/{tripId}/apply-edits`, added during Sprint 15 execution) available both on `/copilot` and as a persistent `<GlobalCopilotDrawer />` across `MainLayout` (`/trips/:id`, `/trips/:id/edit`, Dashboard, etc.) so riders can discuss saved trips grounded in owner-scoped RidePlanner data, inspect AI-proposed updates (with server-resolved Google Places, metadata changes, non-fuel budget estimates, and checklist additions), and explicitly approve/apply them with approval-time Places verification and live Cockpit refresh.
  - Bounded retries (`Retry-After`, exponential backoff + jitter), strict per-attempt and total deadlines, token/prompt/stop caps, and single-retry schema correction.
  - User-scoped rate limiting (`429`) and RFC 7807 `ProblemDetails` mapping (`422`, `429`, `503`, `504`).
  - `sessionStorage` prompt/draft persistence across failures and browser refreshes.
  - Privacy-safe operational telemetry, GCP Maps quota/alert documentation, and comprehensive unit, integration, concurrency, resilience, and frontend tests.

#### Explicitly Out of Scope
- Weather matrix and elevation profiles (**Sprint 16**).
- GPX/KML export and turn-by-turn navigation handoff (**Sprint 17**).
- Offline IndexedDB expedition mode / PWA (**Sprint 18**).
- Shared expeditions, RBAC, SignalR collaboration, and group expense splitting (**Sprints 19–21**).
- Receipt OCR scanner and adaptive packing post-creation assistant (**Sprint 22**).
- Real-time traffic intelligence, autonomous hotel/ticket bookings, or payment execution.
- Multiple concurrent LLM providers in Sprint 15.
- Persisted unapproved drafts in PostgreSQL, background job queues, or multi-step agentic orchestration frameworks.

---

## 5. Target Architecture & End-to-End Flow

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ React 19 SPA (Vercel)                                                        │
│  • LandingPage / HomePage / TripsPage ("Plan with AI" + Manual Create)       │
│  • Copilot Workspace (Prompt, Draft Review/Edit, PlaceAutocomplete Fix-up)   │
│  • State + sessionStorage recovery (prompt & current ExpeditionDraft)        │
└───────────────────────────────┬──────────────────────────────────────────────┘
                                │ HTTPS (Bearer JWT, operation-specific timeout)
                                ▼
┌──────────────────────────────────────────────────────────────────────────────┐
│ RidePlanner.Api (.NET 10 / Cloud Run)                                        │
│  • CopilotController ([Authorize], UserId rate limiters)                     │
│     ├─ POST /api/copilot/drafts/generate                                     │
│     ├─ POST /api/copilot/drafts/refine                                       │
│     └─ POST /api/copilot/drafts/approve                                      │
│  • ExceptionHandlingMiddleware (RFC 7807: 400/401/409/422/429/503/504)       │
└───────────────────────────────┬──────────────────────────────────────────────┘
                                │ MediatR ISender + ValidationBehavior
                                ▼
┌──────────────────────────────────────────────────────────────────────────────┐
│ RidePlanner.Application                                                      │
│  • Commands: GenerateExpeditionDraft, RefineExpeditionDraft, ApproveDraft    │
│  • Abstractions: IExpeditionDraftGenerator, IPlaceResolutionService,         │
│                  IRouteDistanceService                                       │
│  • Deterministic Validation, Location Verification, Fuel & Domain Mapping    │
└──────────────┬─────────────────────────────┬─────────────────────────────────┘
               │                             │
               ▼                             ▼
┌─────────────────────────────┐  ┌─────────────────────────────────────────────┐
│ RidePlanner.Infrastructure  │  │ RidePlanner.Domain + PostgreSQL (Neon)      │
│  • GeminiExpeditionDraftGen │  │  • Reuses Trip, TripStop, TripStopReconciler│
│    (Gemini Interactions API)│  │    Accommodation, TripBudget, BudgetEstimate│
│  • GooglePlacesResolution   │  │    ChecklistCategory, ChecklistItem         │
│  • GoogleRoutesDistanceSvc  │  │  • Persisted ONLY upon explicit approval    │
│    (Server-side GCP key)    │  │    with unique idempotency constraint       │
└─────────────────────────────┘  └─────────────────────────────────────────────┘
```

### Unauthenticated Landing Page → Auth → Copilot Handoff
1. An anonymous visitor on `/` clicks **"Plan with AI"** or selects an inspiration chip on `LandingPage.tsx`.
2. The prompt text is saved to `sessionStorage` and the user is routed to `/login` or `/register` with a `returnTo=/copilot` (or `/trips/new?mode=ai`) target.
3. After email/password or Google OAuth sign-in completes (`AuthCallbackPage` / `LoginPage` / `RegisterPage`), the router restores the target route and hydrates the saved prompt into the Copilot workspace—zero re-typing required.
4. *(Why authenticated-only?)* Requiring authentication before calling `/api/copilot/*` prevents anonymous LLM and Google Places/Routes API abuse, enables per-user rate limiting, and gives the Copilot access to `UserProfile` defaults (`PreferredCurrencyCode`, `DistanceUnit`, `DefaultFuelEfficiencyKmPerLitre`).

---

## 6. Sprint 15 Architecture Decision Records (ADRs)

> **Documentation Note:** The decisions below (`ADR-0023` through `ADR-0027`) have been extracted into standalone ADR files under [docs/ADRs/](../ADRs) — extending the existing sequence ([0001–0022](../ADRs/0022-authentication-endpoint-rate-limiting.md)):
> - [0023 — Client-Held Ephemeral ExpeditionDrafts](../ADRs/0023-client-held-ephemeral-expedition-drafts.md)
> - [0024 — Provider-Agnostic AI Abstractions & Gemini Interactions API](../ADRs/0024-provider-agnostic-ai-abstractions-and-gemini.md)
> - [0025 — Server-Side Google Places Authority & Approval Verification](../ADRs/0025-server-side-google-places-authority.md)
> - [0026 — Optional AI Configuration & Graceful Degradation](../ADRs/0026-optional-ai-and-graceful-degradation.md)
> - [0027 — Explicit Approval Gate & Race-Safe Idempotent Persistence](../ADRs/0027-explicit-approval-gate-and-idempotent-persistence.md)

### ADR-0023 (Proposed): Client-Held Ephemeral `ExpeditionDraft`s vs. Database Draft Persistence
- **Problem:** Users need iterative review, manual edits, and conversational refinement before creating a trip, without polluting PostgreSQL with abandoned AI proposals.
- **Decision:** Keep unapproved `ExpeditionDraft`s strictly ephemeral—generated by the backend, held in React state and `sessionStorage`, sent back on `refine` and `approve`, and never persisted in a database draft table, cache, or signed token.
- **Consequences:**
  - *Pros:* Zero schema bloat for abandoned drafts, zero stale-cache synchronization bugs, simple stateless API scaling on Cloud Run.
  - *Cons:* Drafts do not sync across devices prior to approval, and the client payload must be treated as untrusted and fully re-validated/re-verified at approval.

### ADR-0024 (Proposed): Provider-Agnostic `IExpeditionDraftGenerator` with Gemini Interactions API as Initial Provider
- **Problem:** Directly coupling MediatR handlers to Gemini HTTP contracts would make prompt engineering, testing, and future provider changes invasive.
- **Decision:** Define `IExpeditionDraftGenerator` in `RidePlanner.Application` using RidePlanner-owned request/response models. Implement `GeminiExpeditionDraftGenerator` in `RidePlanner.Infrastructure` using .NET `HttpClient`, `System.Text.Json`, and the **Gemini Interactions API** (consistent with prior experiments). Support only Gemini in Sprint 15.
- **Consequences:**
  - *Pros:* Clean Architecture isolation, deterministic unit/integration testing via fake generators or `HttpMessageHandler`, no vendor types in Domain/Application, easy future provider swap without premature multi-provider complexity.
  - *Cons:* Free-tier model/API availability and rate limits on the Interactions API must be verified against the active Google AI Studio / Gemini key before production enablement (see *Decisions to Validate*).

### ADR-0025 (Proposed): Server-Side Authoritative Google Places Resolution & Approval-Time Verification
- **Problem:** LLMs frequently hallucinate Google `PlaceId`s, street addresses, or lat/lng coordinates, and untrusted client-held drafts can be edited or tampered with between draft generation and final approval.
- **Decision:** Restrict the LLM to emitting human-level location intent (`name`, `searchQuery`, `approximateLocation`). Resolve every stop server-side via `IPlaceResolutionService` backed by a **separate server-side, API-restricted Google Maps key** on the existing billing-linked GCP project (distinct from the browser HTTP-referrer key). Flag ambiguous/unresolved stops on the draft for review UI resolution, and **re-verify every submitted stop's `PlaceId`, address, and coordinates against authoritative Google Places data at `Approve` before persistence**.
- **Consequences:**
  - *Pros:* Authoritative `PlaceId`, `FormattedAddress`, and coordinates guaranteed at both draft and persistence boundaries; partial resolution supported cleanly during drafting; client-submitted location fields are never trusted blindly.
  - *Cons:* Requires enabling Places API (New) & Routes API with a dedicated server key and billing alerts in GCP, and adds bounded Places verification calls on `Approve`.

### ADR-0026 (Proposed): Optional AI Configuration & Graceful Degradation Boundary
- **Problem:** Gemini Flash experiments showed HTTP `503` high-demand failures, and free-tier quotas or missing AI secrets in forks/local environments must not break RidePlanner or force paid AI billing.
- **Decision:** Keep AI configuration (`Copilot:Enabled`, `Copilot:Gemini:ApiKey`) **optional** at startup and do **not** require paid AI billing. `ProductionConfigurationValidator` must not fail startup when AI credentials are absent; when unconfigured, disabled, or outside free-tier capacity, Copilot degrades gracefully while manual trip creation and all core cockpit features remain 100% operational.
- **Consequences:**
  - *Pros:* Zero startup fragility; no unexpected AI billing; clean fallback UX.
  - *Cons:* Requires explicit UI status handling when Copilot is disabled or temporarily unavailable.

### ADR-0027 (Proposed): Explicit Approval Gate, Untrusted Client Re-Validation & Race-Safe Idempotent Trip Creation
- **Problem:** Client-held drafts can be edited, tampered with, or double-submitted concurrently on flaky mobile networks.
- **Decision:** Trips are persisted **only** when the user explicitly triggers `POST /api/copilot/drafts/approve`. The handler runs full FluentValidation + Domain invariant checks, verifies all stop locations against Google Places, recomputes route distance & fuel from the final itinerary, and enforces idempotency via an explicit `ApprovalRequestId` (`Guid`) mapped to a nullable `ApprovalIdempotencyKey` column on `Trip` with a PostgreSQL filtered unique index `(OwnerUserId, ApprovalIdempotencyKey)`. Concurrent duplicate approvals catching a unique-constraint violation retrieve and return the existing `Trip` for that user and key.
- **Consequences:**
  - *Pros:* Guarantees zero duplicate trips even under concurrent race conditions without introducing a draft table; enforces all RidePlanner invariants in one atomic `IUnitOfWork` transaction.
  - *Cons:* Adds one nullable indexed column to `Trips` via a lightweight EF Core migration and requires explicit `23505` unique-violation handling.

---

## 7. `ExpeditionDraft` Contract & Domain Validation Rules

### 7.1 Canonical JSON Structure (Structured Machine-Readable Output Only)
All Copilot endpoints exchange strict JSON (`application/json`). Neither the LLM nor the API returns unstructured markdown prose blobs.

```json
{
  "schemaVersion": "1.0",
  "draftId": "d3f1c8a2-7b4e-4c91-9e2a-1a2b3c4d5e6f",
  "revision": 1,
  "metadata": {
    "name": "Delhi to Ladakh Himalayan Run",
    "description": "5-day high-altitude motorcycle expedition via Manali and Sarchu.",
    "startDate": "2026-06-15",
    "endDate": "2026-06-19",
    "currencyCode": "INR",
    "travelStyle": "AdventureMotorcycle"
  },
  "stops": [
    {
      "draftStopKey": "stop-1",
      "sequence": 1,
      "dayNumber": 1,
      "name": "New Delhi Starting Point",
      "searchQuery": "India Gate, New Delhi, India",
      "approximateLocation": "New Delhi, Delhi, India",
      "category": "Checkpoint",
      "arrivalDate": "2026-06-15",
      "departureDate": "2026-06-15",
      "notes": "Early 05:30 departure; check tyre pressure and chain tension.",
      "resolutionStatus": "Resolved",
      "resolvedPlace": {
        "placeId": "ChIJ...",
        "displayName": "India Gate",
        "formattedAddress": "Kartavya Path, India Gate, New Delhi, Delhi 110001, India",
        "latitude": 28.6129,
        "longitude": 77.2295
      },
      "candidatePlaces": []
    }
  ],
  "accommodations": [
    {
      "draftAccommodationKey": "stay-1",
      "linkedDraftStopKey": "stop-2",
      "name": "Manali Rider Homestay",
      "type": "Homestay",
      "checkInDate": "2026-06-15",
      "checkOutDate": "2026-06-16",
      "estimatedCost": 1800.00,
      "bookingNotes": "Covered motorcycle parking preferred."
    }
  ],
  "budgetAllocations": {
    "targetBudget": 25000.00,
    "nonFuelEstimates": [
      {
        "category": "Accommodation",
        "name": "4 Nights Homestays & Camps",
        "estimatedAmount": 7200.00
      },
      {
        "category": "Food",
        "name": "Daily Rider Meals & Hydration",
        "estimatedAmount": 5000.00
      },
      {
        "category": "TollsAndPermits",
        "name": "Rohtang / Inner Line Permits & Highway Tolls",
        "estimatedAmount": 1200.00
      },
      {
        "category": "Miscellaneous",
        "name": "Emergency Buffer & Minor Spares",
        "estimatedAmount": 2000.00
      }
    ]
  },
  "fuelContext": {
    "status": "Computed",
    "authoritativeRouteDistanceKm": 985.4,
    "vehicleMileageKmPerLitre": 30.0,
    "fuelPricePerLitre": 100.0,
    "estimatedFuelLitres": 32.85,
    "estimatedFuelCost": 3284.67,
    "notes": "Computed deterministically by RidePlanner from resolved route geometry and profile mileage."
  },
  "checklist": {
    "categories": [
      {
        "name": "High-Altitude & Permits",
        "items": [
          { "title": "Carry 4x photocopies of DL, RC, Insurance & PUC", "isRequired": true },
          { "title": "Thermal base layers & waterproof riding gloves", "isRequired": true }
        ]
      }
    ]
  },
  "resolutionStatus": {
    "overall": "Partial",
    "resolvedStopCount": 4,
    "ambiguousStopCount": 1,
    "unresolvedStopCount": 0
  },
  "warnings": [
    {
      "code": "PLACE_AMBIGUOUS",
      "targetKey": "stop-3",
      "message": "Multiple matches found for 'Sarchu Camp'. Please confirm exact stop location before approving."
    }
  ]
}
```

### 7.2 Contract Rules, Bounds & Alignment with RidePlanner Domain

| Section | Field / Rule | Validation & Domain Mapping Constraint |
|---|---|---|
| **Envelope** | `schemaVersion` | Must equal `"1.0"`. Reject incompatible versions with `400`/`422` and prompt user to regenerate. |
| **Envelope** | `draftId`, `revision` | `draftId` non-empty `Guid`; `revision >= 1` (incremented on each `refine`). |
| **Metadata** | `name` | Required, trimmed, 3–100 chars (matches `CreateTripCommandValidator` & frontend `createTripSchema`). |
| **Metadata** | `description` | Optional, max 500 chars (matches `createTripSchema`; DB allows 1000). |
| **Metadata** | `startDate`, `endDate` | ISO `YYYY-MM-DD`; `endDate >= startDate`; max duration capped (configurable initial target: **30 days**) to bound itinerary/cost size. |
| **Metadata** | `currencyCode` | Must be in `UserProfile.SupportedCurrencies` (`INR`, `USD`, `EUR`, `GBP`); seeded from `UserProfile.PreferredCurrencyCode`. |
| **Stops** | Count & `sequence` | Minimum **1 stop** (recommended ≥2 for routing), maximum **25 stops** per draft (configurable initial cap). `sequence` strictly contiguous `1..N`. |
| **Stops** | `name`, `notes` | `name`: required, 1–100 chars (`tripStopSchema` max 100; DB 200). `notes`: optional, max 500 chars (`tripStopSchema` max 500; DB 2000). |
| **Stops** | `category` | Must map to `TripStopCategory` (`Destination`, `Hotel`, `Fuel`, `Food`, `Break`, `Attraction`, `Checkpoint`). |
| **Stops** | `arrivalDate`, `departureDate` | Both within `[metadata.startDate, metadata.endDate]` and `departureDate >= arrivalDate` (enforced by `CreateTripStopCommandHandler`). |
| **Stops** | `resolutionStatus` & `resolvedPlace` | Enum: `Resolved`, `Ambiguous`, `Unresolved`. Non-empty addresses and valid coordinate ranges alone are **not sufficient** at approval. Every stop submitted for approval must carry a verified Google `PlaceId` (either selected via `PlaceAutocomplete` / candidate chip or resolved server-side) that passes **backend Google Places verification** (`VerifyPlaceByIdAsync`) before persistence; client-supplied `formattedAddress`, `latitude`, and `longitude` are always overwritten by authoritative Places data. Unresolved/ambiguous stops block approval with structured `422`/`400` field errors until resolved in the review UI. |
| **Accommodations** | `linkedDraftStopKey` | Must reference an existing `stops[].draftStopKey`. At approval, linked stays are created via `Accommodation.Create` bound to the created `TripStop` (with `TripStopCategory.Hotel` alignment, matching `CreateAccommodationCommandHandler`). |
| **Accommodations** | `type`, dates, `estimatedCost` | `type` in `AccommodationType` (`Hotel`, `Hostel`, `Homestay`, `Resort`, `Campsite`, `Other`); `checkOutDate >= checkInDate` within trip dates; `estimatedCost >= 0`. |
| **Budget** | `targetBudget` | Optional/nullable or `>= 0` (precision `18,2`). |
| **Budget** | `nonFuelEstimates` | `category` **must NOT** be `BudgetCategoryType.Fuel` (only `Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`); `name` 1–200 chars; `estimatedAmount >= 0`. |
| **FuelContext** | `status` | `PendingRoute` (when `<2` verified stops, any stop unresolved, or Google Routes API unavailable), `PendingVehicleProfile` (when route distance is known but mileage/fuel price is missing), or `Computed`. |
| **FuelContext** | Calculation ownership | Never generated by AI and never trusted from client payload. When `status == PendingRoute` or `PendingVehicleProfile`, `authoritativeRouteDistanceKm` (if unavailable), `estimatedFuelLitres`, and `estimatedFuelCost` remain `null`. Only when authoritative route distance `> 0`, `vehicleMileageKmPerLitre > 0`, and `fuelPricePerLitre > 0` are present are fuel values computed deterministically via RidePlanner's `TripBudget.CalculateFuelEstimate` formula. |
| **Checklist** | `categories` & `items` | Category `name` 1–100 chars; item `title` 1–200 chars; configurable initial caps (e.g., max 10 categories, max 25 items/category). At approval, `Trip.InitializeDefaultChecklist()` seeds baseline safety items and merges AI-suggested categories cleanly without duplicating default category names. |

### 7.3 Editable vs. Server-Owned Fields
- **User-Editable in Review UI:** `metadata.*`, `stops[].name`, `stops[].category`, `stops[].arrivalDate`, `stops[].departureDate`, `stops[].notes`, `stops[].sequence` (reorder/add/remove), stop location selection (via `PlaceAutocomplete` or `candidatePlaces`), `accommodations.*`, `budgetAllocations.*`, `fuelContext.vehicleMileageKmPerLitre` & `fuelContext.fuelPricePerLitre`, and `checklist.*`.
- **Server-Owned (Never Trusted from AI or Client Raw Input):** `resolvedPlace.placeId`, `resolvedPlace.formattedAddress`, `resolvedPlace.latitude`, `resolvedPlace.longitude` (always verified/overwritten via `IPlaceResolutionService` on the server), `fuelContext.authoritativeRouteDistanceKm`, `fuelContext.estimatedFuelLitres`, `fuelContext.estimatedFuelCost`, and final `Trip.Id` / `OwnerUserId`.

---

## 8. Backend Design & Implementation Plan

### 8.1 Application Layer (`RidePlanner.Application`)
Following existing vertical-slice feature organization (`Features/Trips`, `Features/TripStops`, `Features/Budgets`):

1. **Provider-Independent Abstractions (`Abstractions/Copilot/`):**
   - `IExpeditionDraftGenerator`:
     - `Task<AiDraftGenerationResult> GenerateAsync(AiDraftGenerationRequest request, CancellationToken cancellationToken)`
     - `Task<AiDraftGenerationResult> RefineAsync(AiDraftRefinementRequest request, CancellationToken cancellationToken)`
   - `IPlaceResolutionService`:
     - `Task<PlaceResolutionOutcome> ResolvePlaceAsync(string searchQuery, string? approximateLocation, CancellationToken cancellationToken)`
     - `Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(string placeId, CancellationToken cancellationToken)` *(authoritative verification used at approval and when validating Place selections)*
   - `IRouteDistanceService`:
     - `Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(IReadOnlyList<VerifiedWaypoint> orderedWaypoints, CancellationToken cancellationToken)` *(returns authoritative distance or structured unavailable/pending status; never throws fatal errors on transient route misses)*
   - Notice: **No** Gemini, Google SDK, or HTTP types appear in `RidePlanner.Application`.

2. **MediatR Commands & Validators (`Features/Copilot/`):**
   - **`GenerateExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Validates `Prompt` (required, 10–1500 chars), optional `PreferredStartDate`, optional `TargetBudget`, optional `VehicleMileageKmPerLitre`.
     - Loads authenticated user's `UserProfile` via `IUserProfileRepository` to inject currency, distance unit, and default vehicle efficiency into context.
     - Calls `IExpeditionDraftGenerator.GenerateAsync(...)` (internal AI schema contract excludes `PlaceId`, `Latitude`, `Longitude`, `FormattedAddress`, and fuel estimates).
     - Runs deterministic server-side normalization + `IPlaceResolutionService.ResolvePlaceAsync` over the AI's candidate stops (bounded by configurable concurrency, e.g., initial target `SemaphoreSlim(4)`).
     - Computes authoritative route distance via `IRouteDistanceService` **only** if `>=2` contiguous stops are `Resolved` (otherwise leaves `FuelContext.Status = PendingRoute` with `null` fuel values). When distance + mileage + fuel price exist, populates deterministic `FuelContext`.
     - Validates final `ExpeditionDraft` invariants and returns `ExpeditionDraftDto`.
   - **`RefineExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Validates `CurrentDraft` (schema version, bounds) and `Instruction` (required, 3–600 chars).
     - Sends sanitized `CurrentDraft` + `Instruction` to `IExpeditionDraftGenerator.RefineAsync(...)`.
     - Increments `revision`, resolves any new/modified stop queries via `IPlaceResolutionService.ResolvePlaceAsync`, re-verifies any retained `PlaceId`s via `VerifyPlaceByIdAsync` (using short-lived cache where configured), recomputes authoritative route distance and deterministic `FuelContext`, and returns updated `ExpeditionDraftDto`.
   - **`ApproveExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Input: `{ Guid ApprovalRequestId, ExpeditionDraftDto Draft }`.
     - Validates `CurrentUserService.UserId` (`UnauthorizedException` if missing).
     - **Idempotency Pre-Check:** Queries `_tripRepository` for an existing `Trip` with `(OwnerUserId == currentUserId && ApprovalIdempotencyKey == request.ApprovalRequestId)`. If found, immediately returns the existing `TripResponse` (`200 OK`).
     - **Untrusted Payload Validation:** Runs strict `ApproveExpeditionDraftCommandValidator` (FluentValidation) covering all bounds, dates, enums, non-fuel budget categories, and accommodation stop-key links.
     - **Mandatory Approval-Time Google Places Verification:** For every stop in `request.Draft.Stops`:
       - Requires a valid `PlaceId` (or attempts single server-side `ResolvePlaceAsync` if the user supplied an updated query without selecting an autocomplete result); rejects approval with `422`/`400` if any stop remains `Ambiguous` or `Unresolved` so the user fixes it in the review UI.
       - Calls `IPlaceResolutionService.VerifyPlaceByIdAsync(placeId)` on **every** stop and **overwrites** `formattedAddress`, `latitude`, `longitude`, and canonical `placeId` with authoritative Google Places data—ignoring all client-submitted address/coordinate values.
     - **Authoritative Route & Fuel Recomputation:** Discards any client-submitted `fuelContext.authoritativeRouteDistanceKm`, `estimatedFuelLitres`, and `estimatedFuelCost`. Calls `IRouteDistanceService.ComputeDrivingDistanceKmAsync` on the **final verified ordered stops**:
       - If authoritative distance `> 0` and valid mileage + fuel price exist, invokes `trip.Budget.CalculateFuelEstimate(...)` inside Domain.
       - If route distance is unavailable (`<2` stops or Routes API failure/timeout), omits the auto-calculated fuel estimate cleanly—subsequent route and fuel calculations in the trip cockpit (`TripDetailsPage`) use RidePlanner's existing [routeService.ts](../../frontend/src/shared/maps/services/routeService.ts) + `FuelCalculatorDialog` (`POST /api/trips/{tripId}/budget/fuel-estimate`) over the persisted `TripStop`s.
     - **Atomic Domain Persistence & Concurrency Race Handling:** Reuses RidePlanner domain constructors and methods inside a single EF Core execution-strategy transaction (`DbContext.Database.CreateExecutionStrategy()` on relational providers + `IUnitOfWork.SaveChangesAsync`):
       1. `Trip.Create(currentUserId, name, description, startDate, endDate)` + `ApprovalIdempotencyKey` assignment.
       2. `TripStop.Create(...)` using **server-verified** `PlaceId`, `FormattedAddress`, `Latitude`, `Longitude` + `TripStopReconciler.Reconcile(...)`.
       3. `Accommodation.Create(...)` for each lodging entry linked to its reconciled `TripStop` (ensuring `TripStopCategory.Hotel` and avoiding double-counting accommodation estimates).
       4. `trip.InitializeBudget()` + `trip.Budget.UpdateTargetBudget(...)` + `trip.Budget.SyncAccommodationEstimate(...)` + `trip.Budget.AddEstimate(...)` for non-fuel allocations + `trip.Budget.CalculateFuelEstimate(...)` only when authoritative distance & fuel parameters are complete.
       5. `trip.InitializeDefaultChecklist()` + merge AI-suggested `ChecklistCategory`/`ChecklistItem` entries (case-insensitive category deduplication and item length/order enforcement).
       6. **Unique-Constraint Race Handling:** If two concurrent `Approve` requests with the same `ApprovalRequestId` pass the pre-check simultaneously and race into `SaveChangesAsync`, catch the PostgreSQL unique-constraint violation (`PostgresErrorCodes.UniqueViolation` / `23505` on the `(OwnerUserId, ApprovalIdempotencyKey)` index), discard tracked pending changes, retrieve the winning `Trip` for `(currentUserId, request.ApprovalRequestId)`, and return `200 OK` with that `TripResponse`.

### 8.2 Infrastructure Layer (`RidePlanner.Infrastructure`)
1. **`GeminiExpeditionDraftGenerator`:**
   - Registered via `services.AddHttpClient<IExpeditionDraftGenerator, GeminiExpeditionDraftGenerator>()`.
   - Calls the **Gemini Interactions API** using typed `CopilotSettings` (`Enabled`, `ApiKey`, `Model`, `BaseUrl`, `MaxOutputTokens`, `PerAttemptTimeoutSeconds`, `TotalTimeoutSeconds`, `MaxRetries`).
   - Requests strict structured JSON output via schema constraints matching the internal AI draft schema (intent-only location fields; no `PlaceId`/coordinates/fuel cost).
   - **Single Schema-Correction Attempt:** If Gemini returns HTTP 200 with malformed JSON or schema-violating structure, executes **at most 1** corrective follow-up request passing the validation errors back to Gemini; if still invalid, throws `CopilotInvalidOutputException` → HTTP `422`.
2. **`GooglePlacesResolutionService` & `GoogleRoutesDistanceService`:**
   - Both registered via `services.AddHttpClient<...>()` and configured with `GoogleMapsServerSettings:ServerApiKey` (a separate **API-restricted** key on RidePlanner's existing billing-linked GCP project—never the browser HTTP-referrer key).
   - **`GooglePlacesResolutionService`:** Executes Places API (New) Text Search (`ResolvePlaceAsync`) and Place Details (`VerifyPlaceByIdAsync`) using minimal field masks (`places.id`, `places.displayName`, `places.formattedAddress`, `places.location`) to control cost and latency.
     - Classifies search results as `Resolved` (single confident match), `Ambiguous` (up to 3 candidate matches), or `Unresolved` (zero matches or upstream Places failure, logged in `warnings[]` without aborting `Generate`/`Refine`).
     - Uses short-lived in-memory caching (`IMemoryCache`, configurable initial target e.g. `15 minutes` TTL keyed by normalized query / `PlaceId`) to avoid redundant Places billing across refinements and approval verification.
   - **`GoogleRoutesDistanceService`:** Calls **Google Routes API** (`computeRoutes`) using minimal field mask `routes.distanceMeters` (excluding polylines, traffic-aware routing, or toll add-on SKUs to minimize cost), bounded timeout, and `IMemoryCache` keyed by ordered `PlaceId`s/coordinates. On upstream failure/timeout, degrades cleanly to `PendingRoute` rather than failing generation or approval.
3. **Database Migration (Lightweight Idempotency Column Only):**
   - Add nullable `ApprovalIdempotencyKey` (`Guid?`) to `Trip` and `Trips` table with a PostgreSQL filtered unique index: `CREATE UNIQUE INDEX "IX_Trips_OwnerUserId_ApprovalIdempotencyKey" ON "Trips" ("OwnerUserId", "ApprovalIdempotencyKey") WHERE "ApprovalIdempotencyKey" IS NOT NULL`.
   - Zero draft tables are added.

### 8.3 API Endpoints & Security (`RidePlanner.Api`)
New `CopilotController` (`[Authorize]`, `[ApiController]`, `[Route("api/copilot")]`):

| Endpoint | Request Body | Response | Rate Limit Policy |
|---|---|---|---|
| `POST /api/copilot/drafts/generate` | `GenerateExpeditionDraftRequest` | `200 OK` (`ExpeditionDraftDto`) | `CopilotGenerate` (user-scoped) |
| `POST /api/copilot/drafts/refine` | `RefineExpeditionDraftRequest` | `200 OK` (`ExpeditionDraftDto`) | `CopilotRefine` (user-scoped) |
| `POST /api/copilot/drafts/approve` | `ApproveExpeditionDraftRequest` | `201 Created` (or `200 OK` on idempotent replay) (`TripResponse`) | Standard authenticated limits |
| `GET /api/copilot/status` | — | `{ "enabled": true/false }` | `[Authorize]` |

- **User-Scoped Rate Limiting:** Unlike anonymous Auth policies (which partition by client IP in [RateLimitingExtensions.cs](../../backend/RidePlanner/RidePlanner.Api/Common/RateLimitingExtensions.cs)), `CopilotGenerate` and `CopilotRefine` partition by authenticated `UserId` (`ClaimTypes.NameIdentifier`), with configurable initial targets (e.g., `CopilotGenerate`: 5 req / 5 min; `CopilotRefine`: 15 req / 5 min; `QueueLimit = 0`), returning RFC 7807 `429` with `Retry-After` and `correlationId`.

---

## 9. Resilience, Cost Controls, GCP Configuration & Telemetry

### 9.1 Handling Gemini Flash `503` High-Demand & Upstream Failures
Informed directly by prior Gemini Flash `503` observations:
1. **Retry Eligibility:**
   - **Retryable (Max 2 retries = up to 3 attempts total):** Upstream `503 Service Unavailable`, `429 Too Many Requests`, transient `502`/`504`, `HttpRequestException`, or socket timeout.
   - **Non-Retryable (Fail immediately, 0 retries):** `400 Bad Request`, `401`/`403` invalid API key/permissions, safety/content block, or caller `CancellationToken` cancelled.
2. **`Retry-After` + Bounded Exponential Backoff with Jitter:**
   - If the upstream response includes a `Retry-After` header, honor it **only if** it fits within the remaining total request deadline; otherwise abort immediately with `503`/`504` rather than hanging the request.
   - Without `Retry-After`, apply configurable bounded exponential backoff + jitter (initial target: e.g., `~500ms` then `~1500ms` ± 25% jitter).
3. **Configurable Initial Timeout & Deadline Targets:**
   All timeout, retry, concurrency, and cache TTL values are externalized in configuration (`IOptions<T>`) as **initial targets to validate** during testing and staging:
   - **Generation:** Per-attempt `15s`, total Copilot orchestration deadline `35s` (covers retries/schema correction + Places/Routes resolution).
   - **Refinement:** Per-attempt `12s`, total deadline `30s`.
   - **Approval:** Places verification + Routes recomputation + DB transaction deadline `15s` (zero AI calls).
4. **Input, Output & Cost Caps + Feature Flag Behavior:**
   - Prompt max length: `1500` chars; refinement instruction max length: `600` chars.
   - `maxOutputTokens` capped (configurable initial target: `4096` tokens) and stop count bounded (`<= 25` stops).
   - Configuration switch `Copilot:Enabled` (effective `false` when `ApiKey` is missing or explicitly disabled) allows disabling the feature via configuration without code changes or Docker image rebuilds. *(Note: Changing Cloud Run environment variables creates and rolls out a **new Cloud Run revision**—it is a config-only revision update, not a zero-revision change.)*
   - **No mandatory startup validation:** [ProductionConfigurationValidator.cs](../../backend/RidePlanner/RidePlanner.Api/Common/ProductionConfigurationValidator.cs) explicitly skips `Copilot` and `GoogleMapsServer` failure checks so the app boots normally without AI credentials.

### 9.2 Google Cloud Platform Billing, API Enablement & Quotas
- **Existing Billing-Linked GCP Project:** RidePlanner already operates under an active, billing-linked GCP project. Server-side **Places API (New)** and **Routes API** are provisioned on this same project—**no separate billing account is required** for Maps/Places/Routes services.
- **Separate Restricted Keys:**
  - Browser key (`VITE_GOOGLE_MAPS_API_KEY`): HTTP-referrer restricted (`ride-planner-sand.vercel.app/*`, `localhost:5173/*`), scoped to Maps JS & Places JS.
  - Server key (`GoogleMapsServer:ApiKey` in Cloud Run Secret Manager): **API-restricted** strictly to **Places API (New)** and **Routes API** (never exposed to clients, never referrer-restricted).
- **Mandatory Pre-Implementation Pricing & Quota Controls:**
  - Verify exact active SKUs, free monthly credits, and per-1,000-request pricing for **Places API (New)** (Text Search + Place Details Essentials/Basic field masks) and **Routes API** (Compute Routes Basic `routes.distanceMeters` only) in the existing GCP project before implementation.
  - Configure hard GCP **API quotas** (requests/minute and requests/day caps), **GCP billing budget alerts** (e.g., 50% / 80% / 100% thresholds), and Cloud Monitoring API usage dashboards.
- **Strict Separation from AI Billing:** Paid AI billing must **not** be enabled for Gemini; Gemini runs strictly within permitted free-tier capacity or disables gracefully when unconfigured/exhausted.

### 9.3 Route API Failure Handling & Cost Controls
- **Minimal Cost Footprint:** `GoogleRoutesDistanceService` requests only `routes.distanceMeters` with `travelMode: DRIVE` (avoiding traffic-aware/polyline/toll SKUs), caches results in `IMemoryCache` by ordered verified stop coordinates/PlaceIds, and only executes when `>=2` stops are verified (≤25 waypoints).
- **Non-Blocking Failure Handling:** If Routes API returns an error, exceeds its bounded per-call timeout (configurable initial target: `5s`), or hits quota limits, it returns `RouteDistanceUnavailable` rather than throwing `500`/`503`:
  - During `Generate`/`Refine`: `fuelContext.status` is set to `"PendingRoute"`, fuel fields remain `null`, and a non-blocking warning informs the rider.
  - During `Approve`: Trip creation still succeeds atomically without fabricating a fuel estimate; the rider can compute fuel from the persisted route in the cockpit (`TripDetailsPage`).

### 9.4 RFC 7807 `ProblemDetails` Mapping (`ExceptionHandlingMiddleware`)
Extend [ExceptionHandlingMiddleware.cs](../../backend/RidePlanner/RidePlanner.Api/Middleware/ExceptionHandlingMiddleware.cs) with application-clean Copilot exceptions:

| HTTP Status | Trigger Condition | `ProblemDetails.Title` | Client Behavior |
|---|---|---|---|
| `400 Bad Request` | FluentValidation or `DomainException` on input/draft | `"One or more validation errors occurred."` / `"Bad Request"` | Show field errors; preserve draft/prompt |
| `422 Unprocessable Entity` | AI returned malformed/schema-invalid JSON after 1 correction retry, OR submitted stops failed approval-time Google Places verification | `"Unable to Structure Expedition"` / `"Unverified Stop Locations"` | Preserve prompt/draft; highlight unresolved stops or offer Retry + Manual Fallback |
| `429 Too Many Requests` | App user rate limit OR upstream provider quota exhaustion | `"Too Many Requests"` | Show `Retry-After` wait message; preserve prompt/draft |
| `503 Service Unavailable` | Gemini `503` high-demand retries exhausted, or `Copilot:Enabled == false` | `"AI Copilot Temporarily Unavailable"` | Preserve prompt/draft; highlight Retry + Manual Creation |
| `504 Gateway Timeout` | Total Copilot orchestration deadline exceeded | `"AI Generation Timed Out"` | Preserve prompt/draft; highlight Retry + Manual Creation |

### 9.5 Privacy-Safe Observability & Telemetry
Structured JSON logs (matching Sprint 14's `X-Correlation-ID` pipeline) emit per Copilot operation:
- `CorrelationId`, `UserId` (hashed or GUID only), `Operation` (`Generate` / `Refine` / `Approve`), `Provider` (`Gemini`), `Model`, `LatencyMs`, `RetryCount`, `SchemaCorrectionAttempted`, `InputTokens`, `OutputTokens`, `PlacesResolvedCount`, `PlacesUnresolvedCount`, `RouteStatus` (`Computed` / `PendingRoute`), `Outcome` (`Success` / `422` / `429` / `503` / `504`).
- **Strict Redaction Rule:** **Never** log API keys, authorization headers, raw user prompts, or sensitive itinerary/lodging details.

---

## 10. Frontend Design & UX Plan (`frontend/src/features/copilot/`)

### 10.1 Entry Points & Manual-First Preservation
- **Landing Page ([LandingPage.tsx](../../frontend/src/shared/pages/LandingPage.tsx)):** Add a secondary/hero **"Plan with AI"** CTA alongside existing manual/cockpit CTAs, plus 3 clickable inspiration chips (e.g., *"5-Day Delhi to Ladakh"*, *"Goa Coastal Escape"*, *"Western Ghats Monsoon Ride"*).
- **Dashboard ([HomePage.tsx](../../frontend/src/shared/pages/HomePage.tsx)) & Trips Hub ([TripsPage.tsx](../../frontend/src/features/trips/pages/TripsPage.tsx)):** Provide side-by-side **"Plan with AI"** and **"Manual Expedition"** actions (and update `EmptyState` on `TripsPage` to surface both without hiding `CreateTripDialog`).
- **Dedicated Copilot Route (`/copilot` or `/trips/copilot`):** Protected under `<ProtectedRoute />` inside `MainLayout.tsx`; `/trips/new` ([CreateTripPage.tsx](../../frontend/src/features/trips/pages/CreateTripPage.tsx)) remains 100% intact for manual creation.

### 10.2 Multi-Stage Copilot UI Flow
1. **Prompt & Context Stage:**
   - Multi-line prompt composer with character counter (`1500` max), quick-start chips, optional date/budget hints, and a read-only pill showing seeded `UserProfile` defaults (currency, vehicle mileage).
   - Graceful disabled banner if `enabled === false` with 1-click link to `/trips/new`.
2. **Loading Stage (Indicative Progress Feedback):**
   - Displays an **indicative client-side progress stepper** (timed UX stages such as *"Interpreting route intent..."* → *"Verifying stops with Google Places..."* → *"Preparing draft..."*) with cancel support (`AbortController`). Clearly treated as indicative UI feedback rather than real-time backend progress streaming unless streaming/SSE reporting is added in a future sprint.
3. **Draft Review & Inline Editing Stage:**
   - **Header & Warnings Banner:** Displays `revision` badge and explicit `warnings[]` (e.g., `PLACE_AMBIGUOUS`, `PLACE_UNRESOLVED`, `FUEL_PENDING`).
   - **Trip Metadata Card:** Editable name, start/end dates, description, currency badge.
   - **Itinerary Stops Editor:** Day-grouped stop cards with category selector, dates, notes, reorder/delete, and Place status badges:
     - `Resolved`: Green GPS verified badge with `formattedAddress` and map preview.
     - `Ambiguous`: Shows up to 3 `candidatePlaces` as 1-click selection chips, plus existing [PlaceAutocomplete.tsx](../../frontend/src/shared/maps/components/PlaceAutocomplete.tsx) for custom lookup.
     - `Unresolved`: Highlighted action card embedding `PlaceAutocomplete` so the rider resolves the stop before approval.
   - **Lodging & Checklist Preview:** Editable accommodation cards (type, dates, cost) and expandable checklist categories/items.
   - **Budget & Deterministic Fuel Split Card:** Clearly renders **RidePlanner Fuel Estimate** (computed from authoritative distance + mileage + fuel price, or explicit **"Pending authoritative route"** / **"Pending vehicle mileage"** badge—never an AI placeholder) separately from **AI-Suggested Non-Fuel Allocations** (`Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`).
   - **Conversational Refinement Bar:** Input box (*"Make Day 2 shorter"*, *"Swap night 3 hotel for a campsite"*) calling `POST /api/copilot/drafts/refine` while keeping manual edits synchronized.
4. **Explicit Approval Gate:**
   - Primary button **"Approve & Create Expedition"** generates/holds a stable `approvalRequestId` (`crypto.randomUUID()`) per draft revision to guarantee idempotency across retries/double-clicks, disables duplicate submissions while `isPending`, invalidates `tripKeys.all`, clears `sessionStorage` draft state, and navigates to `/trips/:tripId`.

### 10.3 `sessionStorage` Recovery, Timeouts & Error Fallback
- **Storage Key:** `rideplanner_copilot_session_v1` in `sessionStorage` storing `{ prompt, draft, approvalRequestId, updatedAt }`.
- **Save Rules:** Saved on prompt edit (debounced), on draft generation/refinement response, and on any inline draft edit.
- **Clear Rules:** Cleared **only** upon explicit *"Discard Draft"* action, successful `Approve` navigation to `/trips/:tripId`, or user logout in [AuthProvider.tsx](../../frontend/src/features/auth/context/AuthProvider.tsx#L156-L171).
- **Per-Request Timeout Override:** Keep `timeout: 15000` in [axios.ts](../../frontend/src/api/axios.ts#L12) untouched; pass operation-specific timeout overrides (initial targets: `{ timeout: 45000 }` on `generateDraft`/`refineDraft`, `{ timeout: 25000 }` on `approveDraft`) so client Axios does not abort prematurely before Cloud Run's bounded orchestration deadline.
- **Failure UX:** Reuses `normalizeApiError` (`ApiError`) and [ErrorState.tsx](../../frontend/src/shared/ui/ErrorState.tsx) patterns. On `422`/`429`/`503`/`504`, preserves the prompt and any existing draft in `sessionStorage` and presents **"Try Again"** + **"Create Manually Instead"** (pre-populating `/trips/new` with draft/prompt title and dates if available).

---

## 11. Suggested Implementation Sequence

The phases below represent a **suggested implementation sequence** rather than an inflexible dependency lock (for example, frontend Copilot UI scaffolding against the agreed `ExpeditionDraft` TypeScript contract or Google Places/Routes infrastructure can progress in parallel once Phase 1 contracts are defined):

1. **Phase 1 — Contract, Domain Prep & Application Abstractions:**
   - Define `ExpeditionDraftDto`, `IExpeditionDraftGenerator`, `IPlaceResolutionService`, `IRouteDistanceService`, and Copilot exception types.
   - Add `Trip.ApprovalIdempotencyKey` + EF Core migration with filtered unique index.
2. **Phase 2 — Gemini Interactions API Provider:**
   - Implement `GeminiExpeditionDraftGenerator`, `CopilotSettings`, strict JSON schema payload, single schema-correction retry, token caps, and optional `Copilot:Enabled` config.
3. **Phase 3 — Server-Side Google Places & Route Distance Services:**
   - Verify GCP Places API (New) & Routes API pricing/quotas on the existing GCP project; configure restricted `GoogleMapsServer:ApiKey` and budget alerts.
   - Implement `GooglePlacesResolutionService` (`ResolvePlaceAsync` + `VerifyPlaceByIdAsync`), `GoogleRoutesDistanceService`, `IMemoryCache` caching, and deterministic `FuelContext` builder.
4. **Phase 4 — Refinement, Resilience, Rate Limiting & ProblemDetails:**
   - Wire `Generate` and `Refine` MediatR handlers, `Retry-After` + exponential backoff + jitter (max 2 retries), separate deadlines, `CopilotGenerate`/`CopilotRefine` user-scoped rate limiters, `422`/`429`/`503`/`504` `ExceptionHandlingMiddleware` mappings, and privacy-safe logging.
5. **Phase 5 — Atomic Approval, Location Verification & Race-Safe Idempotency:**
   - Implement `ApproveExpeditionDraftCommand`, FluentValidation tamper checks, mandatory approval-time Google Places verification, final-itinerary route/fuel recomputation, unique-constraint race recovery (`23505` → return existing `Trip`), domain conversion, and `CopilotController`.
6. **Phase 6 — Frontend Copilot Feature & Recovery UX:**
   - Build `features/copilot/` (API client with per-request timeouts, Zod schemas, `sessionStorage` recovery hook, prompt composer, indicative progress UI, draft editor, `PlaceAutocomplete` resolution picker, refinement bar, idempotent approval flow), Landing/Dashboard/Trips entry points, and `AuthProvider` logout cleanup.
7. **Phase 7 — Testing, Hardening & Documentation:**
   - Complete backend unit/integration/concurrency/resilience tests and frontend Vitest suites; update deployment/configuration documentation and validate configurable timeout/concurrency/TTL targets.

---

## 12. Comprehensive Testing & Verification Plan

### 12.1 Backend Automated Tests (`RidePlanner.Domain.Tests`, `RidePlanner.Application.Tests`, `RidePlanner.Api.IntegrationTests`)
- **Schema & Validation:**
  - Valid structured draft generation & `schemaVersion` mismatch rejection.
  - Bounds enforcement: prompt too short/long, >25 stops, >30-day duration, `endDate < startDate`, stop dates outside trip bounds, `departureDate < arrivalDate`, negative budget/accommodation costs, Fuel category rejected in `nonFuelEstimates`, non-existent `linkedDraftStopKey`.
  - Malformed AI JSON triggers at most 1 schema-correction retry; second failure returns RFC 7807 `422`.
- **Resilience & Rate Limiting:**
  - Mock `HttpMessageHandler` returning `503` then `200` succeeds within retry budget.
  - Mock `HttpMessageHandler` returning `503` (3x) exhausts retries and returns RFC 7807 `503`.
  - Mock `429` with `Retry-After` exceeding remaining deadline fails fast without hanging; non-retryable `400`/`401` fails with 0 retries.
  - Timeout cancellation returns RFC 7807 `504`.
  - App user-scoped rate limiter returns `429` with `Retry-After` and `correlationId`.
- **Places, Route & Fuel Ownership:**
  - Authoritative Places `Resolved`, `Ambiguous` (candidate list), `Unresolved`, and partial-failure drafts (2 resolved + 1 unresolved stop).
  - Approval-time `VerifyPlaceByIdAsync` overwrites tampered/forged client `formattedAddress`, `latitude`, and `longitude`; invalid `PlaceId` or unresolved stop is rejected at approval with zero DB writes.
  - Google Routes API unavailable/timeout sets `FuelContext.Status = PendingRoute` (`null` fuel values) cleanly without falling back to AI/client fuel estimates.
  - Deterministic fuel estimate recomputed at approval from final verified itinerary matches `TripBudget.CalculateFuelEstimate` and stays separated from non-fuel estimates.
- **Approval, Concurrency, Security & Startup:**
  - No `Trip` row exists in DB after `Generate` or `Refine`—only after `Approve`.
  - Tampered approval payload returns `400`/`422` with zero partial DB writes (atomic rollback).
  - Duplicate sequential `Approve` with same `ApprovalRequestId` returns existing `Trip` idempotently; cross-user `ApprovalRequestId` does not leak or collide.
  - **Concurrent-Approval Integration Test:** Parallel `Task.WhenAll` submissions of `POST /api/copilot/drafts/approve` with identical `ApprovalRequestId` and valid draft result in exactly 1 persisted `Trip` row, zero `500` errors, and identical `TripResponse.Id` returned to both callers (verifying unique-constraint race recovery against PostgreSQL/relational test fixture).
  - Missing `Copilot` / `GoogleMapsServer` credentials do **not** block startup; manual `POST /api/trips` regression tests continue passing 100%.

### 12.2 Frontend Automated Tests (`Vitest`)
- Prompt submission, indicative loading state, and `422`/`429`/`503`/`504` error normalization preserving prompt and draft.
- 1-click **"Retry"** and **"Create Manually Instead"** fallback navigation.
- Inline editing of trip metadata, stops, lodging, non-fuel budget items, and checklists.
- Unresolved/ambiguous stop resolution via mocked `PlaceAutocomplete` / candidate selection before approval, and explicit pending-route fuel display when route distance is unavailable.
- Conversational refinement updating `revision` while preserving UX state.
- `sessionStorage` recovery across simulated unmount/remount (refresh) and guaranteed cleanup on approval and `AuthProvider.logout()`.
- Duplicate approval submission prevention (`isPending` lock + stable `approvalRequestId`).
- Manual trip creation (`CreateTripDialog` / `CreateTripPage`) regression tests remain green.

---

## 13. Decisions to Validate Before & During Implementation

The following external/environment details are explicitly flagged as **decisions to validate** rather than assumed facts:
1. **Gemini Interactions API Model & Free-Tier Quota Verification:** Confirm the exact Gemini Interactions API endpoint version, supported JSON-schema strictness flags, and current free-tier RPM/TPM limits for the active project key without enabling paid AI billing.
2. **Existing GCP Project Google Places (New) & Routes API Enablement & Pricing:** Confirm API enablement, applicable SKUs/pricing tiers, daily/minute quota limits, and billing alerts for Places API (New) and Routes API on the existing billing-linked GCP project prior to implementation.
3. **Configurable Performance & Timeout Targets:** Validate initial timeout budgets (`15s`/`35s`/`12s`/`30s`/`25s`/`45s`), Places concurrency limit (`SemaphoreSlim(4)`), and `IMemoryCache` TTL (`15 min`) against observed staging latencies and Vercel's `/api/*` rewrite timeout ceiling.
4. **Concurrent Idempotency Test Fixture:** Confirm test coverage strategy so the unique-index `23505` race recovery test executes against a real PostgreSQL container/database (since EF Core's InMemory provider does not enforce relational unique indexes).

---

## 14. Sprint Definition of Done (Acceptance Criteria)

Sprint 15 is **DONE** when all criteria below are verified:
1. **Structured Generation & Versioned Validation:** Natural-language prompts generate valid `ExpeditionDraft` v1.0 JSON via `IExpeditionDraftGenerator` (`GeminiExpeditionDraftGenerator`) with strict server-side schema validation and at most 1 correction retry.
2. **Authoritative Places Resolution & Approval Verification:** All AI-suggested stops are resolved server-side via `IPlaceResolutionService`; ambiguous/unresolved stops are flagged cleanly for review UI resolution; and every submitted stop is verified against Google Places before persistence.
3. **Interactive Review, Editing & Refinement:** Riders can review and manually edit every draft section, resolve flagged stops via `PlaceAutocomplete`, and optionally refine drafts conversationally; `generate → review → approve` works independently of refinement.
4. **Explicit Approval, Zero Unapproved Persistence & Race-Safe Idempotency:** No `Trip` or child record is written to PostgreSQL until explicit approval; client-submitted approval payloads are fully re-validated, persisted atomically, and idempotent across sequential and concurrent duplicate submissions.
5. **Deterministic Route & Fuel Ownership:** AI/client route distances and fuel estimates are never trusted; route distance and fuel are recomputed from the final approved itinerary via RidePlanner's `TripBudget.CalculateFuelEstimate`, or explicitly marked `PendingRoute` when unavailable, and kept separated from AI non-fuel allocations.
6. **Resilience, Rate Limits, GCP Controls & Graceful Degradation:** Bounded retries (max 2, `Retry-After` + backoff + jitter), strict deadlines, user-scoped rate limits (`429`), RFC 7807 error mappings (`422`/`429`/`503`/`504`), GCP Maps key restrictions/quotas/alerts, and `sessionStorage` recovery work end-to-end; missing AI credentials or free-tier unavailability do **not** block startup or require paid AI billing.
7. **Manual Creation Intact:** Existing manual trip creation (`CreateTripDialog`, `CreateTripPage`, `POST /api/trips`) and all existing cockpit workflows remain 100% functional.
8. **Quality Gates & Documentation:** All new and existing backend tests (including concurrent-approval coverage) and frontend Vitest tests pass in Release/CI with zero ESLint warnings, privacy-safe telemetry verified, and configuration/deployment documentation updated.
