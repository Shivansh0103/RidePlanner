# Sprint 15 — AI Expedition Copilot & Structured Expedition Generation

**Status:** Planned  
**Sprint:** 15  
**Version Target:** v0.15.0  
**Theme:** Natural-language expedition drafting, authoritative server-side Google Places resolution, deterministic RidePlanner truth, resilient Gemini Interactions API integration, and explicit-approval trip creation  
**Prerequisites:** Sprint 14.5 — Production Polish, Public Landing, Theme System & OAuth Hardening  

---

## 1. Sprint Goal

Eliminate first-time onboarding friction by introducing an **AI Expedition Copilot** that turns a rider's natural-language road-trip intent into a validated, editable RidePlanner expedition:

```text
Natural-Language Prompt
        ↓
Backend AI Structured Generation (`ExpeditionDraft` v1)
        ↓
Authoritative Server-Side Google Places Resolution & Domain Validation
        ↓
Interactive User Review, Manual Editing & Conversational Refinement
        ↓
Explicit User Approval ("Approve & Create Expedition")
        ↓
Full Server Re-Validation + Idempotent Atomic Persistence (`Trip`, `TripStop`, `Accommodation`, `TripBudget`, `Checklist`)
```

> **Core Architectural Principle:** **AI interprets intent; RidePlanner owns truth.**  
> The AI model acts strictly as a stateless proposal generator. It never creates an approved `Trip`, never writes directly to PostgreSQL, and is never trusted for authoritative `PlaceId`s, coordinates, route distances, fuel costs, or domain invariants.

---

## 2. Why This Sprint Matters & Lessons from Prior Experiments

### 2.1 The Onboarding Friction Gap (Verified Baseline v0.14.5)
Across Sprints 1–14.5, RidePlanner established a complete, multi-tenant road-trip cockpit:
- **Public & Authenticated Entry:** Unauthenticated visitors land on [LandingPage.tsx](file:///d:/Coding/RidePlanner/frontend/src/shared/pages/LandingPage.tsx); authenticated riders manage trips from [HomePage.tsx](file:///d:/Coding/RidePlanner/frontend/src/shared/pages/HomePage.tsx) and [TripsPage.tsx](file:///d:/Coding/RidePlanner/frontend/src/features/trips/pages/TripsPage.tsx).
- **Manual Creation:** Riders currently initialize trips via [CreateTripDialog.tsx](file:///d:/Coding/RidePlanner/frontend/src/features/trips/components/CreateTripDialog.tsx) or [CreateTripPage.tsx](file:///d:/Coding/RidePlanner/frontend/src/features/trips/pages/CreateTripPage.tsx) (`POST /api/trips`), then manually add stops, accommodations, budget estimates, fuel calculations, and checklist items inside [TripDetailsPage.tsx](file:///d:/Coding/RidePlanner/frontend/src/features/trips/pages/TripDetailsPage.tsx).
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
| **Trip Persistence** | `CreateTripCommandHandler` creates `Trip`, calls `InitializeBudget()` & `InitializeDefaultChecklist()`, and persists via `IUnitOfWork`. | `ApproveExpeditionDraftCommandHandler` re-validates untrusted client draft and atomically creates `Trip`, `TripStop`s, `Accommodation`s, `TripBudget`/`BudgetEstimate`s, and `Checklist`s. |
| **Google Places & Routes** | Browser-only via Google Maps JS SDK (`placesService.ts`, `routeService.ts`) using referrer-restricted `VITE_GOOGLE_MAPS_API_KEY`. | Server-side `IPlaceResolutionService` (and optional `IRouteDistanceService` — see *Decisions to Validate*) using a separate API-restricted server key. Client `PlaceAutocomplete` reused to fix unresolved draft stops. |
| **Fuel & Budget Math** | `TripBudget.CalculateFuelEstimate(routeDistanceKm, vehicleMileage, fuelPricePerLiter)` in Domain + `UserProfile` vehicle defaults. | Reuse `TripBudget.CalculateFuelEstimate` and `UserProfile` defaults for deterministic fuel context; keep AI suggestions strictly limited to non-fuel allocations. |
| **Error Handling** | `ExceptionHandlingMiddleware` maps `NotFound` (404), `Conflict` (409), `Unauthorized` (401), `Validation` (400), `Domain` (400), and `500` to RFC 7807 `ProblemDetails`. | Add explicit mappings for Copilot/upstream failures: `422` (invalid AI schema), `429` (rate limit/quota), `503` (provider unavailable/disabled), `504` (timeout). |
| **Rate Limiting** | `RateLimitingExtensions` defines IP-partitioned fixed-window policies for Auth endpoints only (`RateLimitPolicies`). | Add user-partitioned (`OwnerUserId`) fixed-window policies for `POST /api/copilot/drafts/generate` and `/refine`. |
| **Frontend Transport** | `apiClient` in `frontend/src/api/axios.ts` enforces a global `15000ms` timeout and `normalizeApiError`. | Keep global `15000ms` timeout unchanged; pass per-request longer timeout overrides exclusively on Copilot endpoints. |
| **Startup Validation** | `ProductionConfigurationValidator` fails fast on missing DB, JWT, Google OAuth, CORS, FrontendBaseUrl, and Email config. | AI & server Places config are **not** mandatory at startup; missing AI config disables Copilot gracefully with clear status/telemetry. |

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
   - The backend treats the submitted approval payload as **completely untrusted**: every field, bound, date, enum, relationship, and resolved place constraint is re-validated on the server, and approval is **idempotent**.
3. **Server-Side Google Places Authority:**
   - AI outputs only intent fields for locations: `name`, `searchQuery`, `approximateLocation`, `category`, `notes`, and `dayNumber` / `sequence`.
   - The backend resolves candidate locations via a separate **server-side API-restricted Google Places key**.
   - AI-supplied `PlaceId`s, formatted addresses, or coordinates (if ever emitted) are stripped/ignored—never persisted as authoritative.
   - Ambiguous or unresolved places are explicitly flagged on the draft (`ResolutionStatus`), supporting partial resolution without discarding the rest of the trip.
4. **RidePlanner-Owned Route Distance & Fuel Calculation:**
   - Never trust AI-generated route distances or fuel costs.
   - Deterministic fuel estimates are calculated solely by RidePlanner (`TripBudget.CalculateFuelEstimate`) using authoritative route distance + rider vehicle efficiency (`UserProfile.DefaultFuelEfficiencyKmPerLitre` or user-supplied mileage) + fuel price.
   - AI may suggest non-fuel budget allocations (`Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`), kept structurally separate from the deterministic fuel line item.
5. **AI Is Optional & Non-Blocking:**
   - Missing AI credentials must **never** prevent the API from starting in any environment (`Development`, `Testing`, `Production`).
   - Do not assume paid billing or guaranteed Gemini free-tier availability without verification; provide a clean `Copilot:Enabled` feature switch and graceful disablement.
   - Manual trip creation (`CreateTripDialog`, `CreateTripPage`, `POST /api/trips`) remains a first-class workflow at all times.

### 4.2 Scope Boundaries

#### In Scope (Core & Supporting)
- **Core Capabilities:**
  - Natural-language expedition prompt → structured, schema-validated `ExpeditionDraft`.
  - Server-side Google Places resolution with partial-failure flagging.
  - Interactive draft review & manual editing (metadata, stops, unresolved-place fixing via `PlaceAutocomplete`, accommodations, non-fuel budget allocations, checklist items).
  - Explicit approval gate converting a validated draft into persisted RidePlanner domain aggregates.
  - Deterministic fuel calculation separated from AI non-fuel allocations.
- **Supporting Capabilities:**
  - Conversational draft refinement (`POST /api/copilot/drafts/refine`) — *note: `generate → review → approve` must function completely independently even if the user never refines*.
  - Bounded retries (`Retry-After`, exponential backoff + jitter), strict per-attempt and total deadlines, token/prompt/stop caps, and single-retry schema correction.
  - User-scoped rate limiting (`429`) and RFC 7807 `ProblemDetails` mapping (`422`, `429`, `503`, `504`).
  - `sessionStorage` prompt/draft persistence across failures and browser refreshes.
  - Privacy-safe operational telemetry and comprehensive unit, integration, resilience, and frontend tests.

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
│                  IRouteDistanceService (optional/degradable)                 │
│  • Deterministic Validation, Bounds Enforcement & Domain Mapping             │
└──────────────┬─────────────────────────────┬─────────────────────────────────┘
               │                             │
               ▼                             ▼
┌─────────────────────────────┐  ┌─────────────────────────────────────────────┐
│ RidePlanner.Infrastructure  │  │ RidePlanner.Domain + PostgreSQL (Neon)      │
│  • GeminiExpeditionDraftGen │  │  • Reuses Trip, TripStop, TripStopReconciler│
│    (Gemini Interactions API)│  │    Accommodation, TripBudget, BudgetEstimate│
│  • GooglePlacesResolution   │  │    ChecklistCategory, ChecklistItem         │
│    (Server-side API key)    │  │  • Persisted ONLY upon explicit approval    │
└─────────────────────────────┘  └─────────────────────────────────────────────┘
```

### Unauthenticated Landing Page → Auth → Copilot Handoff
1. An anonymous visitor on `/` clicks **"Plan with AI"** or selects an inspiration chip on `LandingPage.tsx`.
2. The prompt text is saved to `sessionStorage` and the user is routed to `/login` or `/register` with a `returnTo=/copilot` (or `/trips/new?mode=ai`) target.
3. After email/password or Google OAuth sign-in completes (`AuthCallbackPage` / `LoginPage` / `RegisterPage`), the router restores the target route and hydrates the saved prompt into the Copilot workspace—zero re-typing required.
4. *(Why authenticated-only?)* Requiring authentication before calling `/api/copilot/*` prevents anonymous LLM/Google Places API abuse, enables per-user rate limiting, and gives the Copilot access to `UserProfile` defaults (`PreferredCurrencyCode`, `DistanceUnit`, `DefaultFuelEfficiencyKmPerLitre`).

---

## 6. Architecture Decision Records (ADRs)

The following ADRs extend the project's existing record sequence ([0001–0022](file:///d:/Coding/RidePlanner/docs/ADRs/0022-authentication-endpoint-rate-limiting.md)):

### ADR-0023: Client-Held Ephemeral `ExpeditionDraft`s vs. Database Draft Persistence
- **Problem:** Users need iterative review, manual edits, and conversational refinement before creating a trip, without polluting PostgreSQL with abandoned AI proposals.
- **Decision:** Keep unapproved `ExpeditionDraft`s strictly ephemeral—generated by the backend, held in React state and `sessionStorage`, sent back on `refine` and `approve`, and never persisted in a database draft table, cache, or signed token.
- **Consequences:**
  - *Pros:* Zero schema bloat for abandoned drafts, zero stale-cache synchronization bugs, simple stateless API scaling on Cloud Run.
  - *Cons:* Drafts do not sync across devices prior to approval, and the client payload must be treated as untrusted and fully re-validated at approval.

### ADR-0024: Provider-Agnostic `IExpeditionDraftGenerator` with Gemini Interactions API as Initial Provider
- **Problem:** Directly coupling MediatR handlers to Gemini HTTP contracts would make prompt engineering, testing, and future provider changes invasive.
- **Decision:** Define `IExpeditionDraftGenerator` in `RidePlanner.Application` using RidePlanner-owned request/response models. Implement `GeminiExpeditionDraftGenerator` in `RidePlanner.Infrastructure` using .NET `HttpClient`, `System.Text.Json`, and the **Gemini Interactions API** (consistent with prior experiments). Support only Gemini in Sprint 15.
- **Consequences:**
  - *Pros:* Clean Architecture isolation, deterministic unit/integration testing via fake generators or `HttpMessageHandler`, no vendor types in Domain/Application, easy future provider swap without premature multi-provider complexity.
  - *Cons:* Free-tier model/API availability and rate limits on the Interactions API must be verified against the active Google AI Studio / Gemini key before production enablement (see *Decisions to Validate*).

### ADR-0025: Server-Side Authoritative Google Places Resolution
- **Problem:** LLMs frequently hallucinate Google `PlaceId`s, street addresses, or lat/lng coordinates, while RidePlanner's `TripStop` requires valid `FormattedAddress` and accurate coordinates for route mapping.
- **Decision:** Restrict the LLM to emitting human-level location intent (`name`, `searchQuery`, `approximateLocation`). Resolve every stop (and lodging location) server-side via `IPlaceResolutionService` backed by a **separate server-side, API-restricted Google Places API key** (never the browser HTTP-referrer key). Flag ambiguous or unresolved locations cleanly on the draft.
- **Consequences:**
  - *Pros:* Authoritative `PlaceId`, `FormattedAddress`, and coordinates; partial resolution works smoothly; browser-side `PlaceAutocomplete` handles manual user resolution of flagged stops.
  - *Cons:* Introduces a second Google API key in Cloud Run configuration and adds outbound Places API latency to draft generation/refinement.

### ADR-0026: Optional AI Configuration & Graceful Degradation Boundary
- **Problem:** Gemini Flash experiments showed HTTP `503` high-demand failures, and free-tier quotas or missing secrets in forks/local environments must not break RidePlanner.
- **Decision:** Make Copilot configuration (`Copilot:Enabled`, `Copilot:Gemini:ApiKey`, `GooglePlaces:ServerApiKey`) **optional** at startup. `ProductionConfigurationValidator` must not fail startup when AI keys are absent; instead, the Copilot capability reports disabled/unavailable cleanly while manual trip creation, viewing, budgeting, and cockpit features remain 100% operational.
- **Consequences:**
  - *Pros:* Zero startup fragility; clean portfolio/demo deployment even without paid AI billing; resilient fallback UX.
  - *Cons:* Requires explicit UI status handling when Copilot is disabled or temporarily unavailable.

### ADR-0027: Explicit Approval Gate, Untrusted Client Re-Validation & Idempotent Trip Creation
- **Problem:** Client-held drafts can be edited, tampered with, or double-submitted on flaky mobile networks.
- **Decision:** Trips are persisted **only** when the user explicitly triggers `POST /api/copilot/drafts/approve`. The handler runs full FluentValidation + Domain invariant checks on the submitted draft, re-verifies resolved stop/budget bounds, and enforces idempotency via an explicit `ApprovalRequestId` (`Guid`) mapped to a nullable `ApprovalIdempotencyKey` column on `Trip` with a filtered unique index `(OwnerUserId, ApprovalIdempotencyKey)`.
- **Consequences:**
  - *Pros:* Guarantees no duplicate trips on double-clicks or network retries without introducing a draft table; enforces all RidePlanner invariants in one atomic `IUnitOfWork` transaction.
  - *Cons:* Adds one nullable indexed column to `Trips` via a lightweight EF Core migration.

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
| **Metadata** | `startDate`, `endDate` | ISO `YYYY-MM-DD`; `endDate >= startDate`; max duration capped (e.g., **30 days**) to bound itinerary/cost size. |
| **Metadata** | `currencyCode` | Must be in `UserProfile.SupportedCurrencies` (`INR`, `USD`, `EUR`, `GBP`); seeded from `UserProfile.PreferredCurrencyCode`. |
| **Stops** | Count & `sequence` | Minimum **1 stop** (recommended ≥2 for routing), maximum **25 stops** per draft. `sequence` strictly contiguous `1..N`. |
| **Stops** | `name`, `notes` | `name`: required, 1–100 chars (`tripStopSchema` max 100; DB 200). `notes`: optional, max 500 chars (`tripStopSchema` max 500; DB 2000). |
| **Stops** | `category` | Must map to `TripStopCategory` (`Destination`, `Hotel`, `Fuel`, `Food`, `Break`, `Attraction`, `Checkpoint`). |
| **Stops** | `arrivalDate`, `departureDate` | Both within `[metadata.startDate, metadata.endDate]` and `departureDate >= arrivalDate` (enforced by `CreateTripStopCommandHandler`). |
| **Stops** | `resolutionStatus` & `resolvedPlace` | Enum: `Resolved`, `Ambiguous`, `Unresolved`. `Resolved` requires non-empty `placeId`, `formattedAddress` (≤500 chars), and valid `latitude` (`[-90, 90]`) / `longitude` (`[-180, 180]`). **Rule for Approval:** Every stop must have a non-empty `formattedAddress` (required by `TripStop.Validate`)—either resolved via Google Places or explicitly confirmed by the user in review UI (`PlaceAutocomplete` or explicit fallback). |
| **Accommodations** | `linkedDraftStopKey` | Must reference an existing `stops[].draftStopKey`. At approval, linked stays are created via `Accommodation.Create` bound to the created `TripStop` (with `TripStopCategory.Hotel` alignment, matching `CreateAccommodationCommandHandler`). |
| **Accommodations** | `type`, dates, `estimatedCost` | `type` in `AccommodationType` (`Hotel`, `Hostel`, `Homestay`, `Resort`, `Campsite`, `Other`); `checkOutDate >= checkInDate` within trip dates; `estimatedCost >= 0`. |
| **Budget** | `targetBudget` | Optional/nullable or `>= 0` (precision `18,2`). |
| **Budget** | `nonFuelEstimates` | `category` **must NOT** be `BudgetCategoryType.Fuel` (only `Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`); `name` 1–200 chars; `estimatedAmount >= 0`. |
| **FuelContext** | `status` | `Computed`, `PendingRoute` (when `<2` resolved stops or route service unavailable), or `PendingVehicleProfile` (when mileage/fuel price missing). |
| **FuelContext** | Calculation ownership | Never generated by AI. Computed solely from `authoritativeRouteDistanceKm > 0`, `vehicleMileageKmPerLitre > 0`, and `fuelPricePerLitre > 0` via `TripBudget.CalculateFuelEstimate`. |
| **Checklist** | `categories` & `items` | Category `name` 1–100 chars; item `title` 1–200 chars; max categories (e.g. 10) and items per category (e.g. 25). At approval, `Trip.InitializeDefaultChecklist()` seeds baseline safety items OR merges AI-suggested categories cleanly without duplicating default category names. |

### 7.3 Editable vs. Server-Owned Fields
- **User-Editable in Review UI:** `metadata.*`, `stops[].name`, `stops[].category`, `stops[].arrivalDate`, `stops[].departureDate`, `stops[].notes`, `stops[].sequence` (reorder/add/remove), stop location (via `PlaceAutocomplete`), `accommodations.*`, `budgetAllocations.*`, `fuelContext.vehicleMileageKmPerLitre` & `fuelContext.fuelPricePerLitre`, and `checklist.*`.
- **Server-Owned (Never Trusted from AI or Client Raw Input):** `resolvedPlace` coordinates/PlaceId unless selected via verified Google Places (`PlaceAutocomplete` or server `IPlaceResolutionService`), `fuelContext.authoritativeRouteDistanceKm`, `fuelContext.estimatedFuelLitres`, `fuelContext.estimatedFuelCost`, and final `Trip.Id` / `OwnerUserId`.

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
   - `IRouteDistanceService` *(optional/degradable)*:
     - `Task<decimal?> ComputeDrivingDistanceKmAsync(IReadOnlyList<GeoCoordinate> orderedWaypoints, CancellationToken cancellationToken)`
   - Notice: **No** Gemini, Google SDK, or HTTP types appear in `RidePlanner.Application`.

2. **MediatR Commands & Validators (`Features/Copilot/`):**
   - **`GenerateExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Validates `Prompt` (required, 10–1500 chars), optional `PreferredStartDate`, optional `TargetBudget`, optional `VehicleMileageKmPerLitre`.
     - Loads authenticated user's `UserProfile` via `IUserProfileRepository` to inject currency, distance unit, and default vehicle efficiency into context.
     - Calls `IExpeditionDraftGenerator.GenerateAsync(...)` (internal AI schema contract excludes `PlaceId`, `Latitude`, `Longitude`, `FormattedAddress`, and fuel estimates).
     - Runs deterministic server-side normalization + `IPlaceResolutionService` over the AI's candidate stops (bounded concurrency, e.g. `SemaphoreSlim(4)`).
     - Computes authoritative route distance (if `>=2` resolved stops) and deterministic fuel estimate (`FuelContext`) using RidePlanner math.
     - Validates final `ExpeditionDraft` invariants and returns `ExpeditionDraftDto`.
   - **`RefineExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Validates `CurrentDraft` (schema version, bounds) and `Instruction` (required, 3–600 chars).
     - Sends sanitized `CurrentDraft` + `Instruction` to `IExpeditionDraftGenerator.RefineAsync(...)`.
     - Increments `revision`, re-resolves any new or modified stop queries via `IPlaceResolutionService` (reusing already-resolved verified places when unchanged, or re-verifying against Places when modified), recomputes deterministic `FuelContext`, and returns updated `ExpeditionDraftDto`.
   - **`ApproveExpeditionDraftCommand` + `Validator` + `Handler`:**
     - Input: `{ Guid ApprovalRequestId, ExpeditionDraftDto Draft }`.
     - Validates `CurrentUserService.UserId` (`UnauthorizedException` if missing).
     - **Idempotency Check:** Queries `_tripRepository` for an existing `Trip` with `(OwnerUserId == currentUserId && ApprovalIdempotencyKey == request.ApprovalRequestId)`. If found, immediately returns the existing `TripResponse` (`200 OK`) without creating duplicates.
     - **Untrusted Payload Validation:** Runs strict `ApproveExpeditionDraftCommandValidator` (FluentValidation) covering all bounds, dates, enums, non-fuel budget categories, accommodation stop-key links, and non-empty stop addresses.
     - **Authoritative Stop Verification:** Rejects any stop missing `FormattedAddress`; strips/rejects `PlaceId`s paired with invalid coordinates; reconciles stop order via `TripStopReconciler.Reconcile(...)`.
     - **Atomic Domain Persistence:** Reuses RidePlanner domain constructors and methods inside a single EF Core execution-strategy transaction (`IUnitOfWork.SaveChangesAsync` + `DbContext.Database.CreateExecutionStrategy()` on relational providers):
       1. `Trip.Create(currentUserId, name, description, startDate, endDate)` + `ApprovalIdempotencyKey` assignment.
       2. `TripStop.Create(...)` for each stop + `TripStopReconciler.Reconcile(...)`.
       3. `Accommodation.Create(...)` for each lodging entry linked to its reconciled `TripStop` (ensuring `TripStopCategory.Hotel` and avoiding double-counting accommodation estimates).
       4. `trip.InitializeBudget()` + `trip.Budget.UpdateTargetBudget(...)` + `trip.Budget.SyncAccommodationEstimate(...)` + `trip.Budget.AddEstimate(...)` for non-fuel allocations + `trip.Budget.CalculateFuelEstimate(...)` when deterministic fuel context is complete (`RouteDistanceKm > 0`, `Mileage > 0`, `FuelPrice > 0`).
       5. `trip.InitializeDefaultChecklist()` + merge AI-suggested `ChecklistCategory`/`ChecklistItem` entries (case-insensitive category deduplication and item length/order enforcement).
       6. Persist atomically via `_unitOfWork.SaveChangesAsync(cancellationToken)`.

### 8.2 Infrastructure Layer (`RidePlanner.Infrastructure`)
1. **`GeminiExpeditionDraftGenerator`:**
   - Registered via `services.AddHttpClient<IExpeditionDraftGenerator, GeminiExpeditionDraftGenerator>()`.
   - Calls the **Gemini Interactions API** using typed `CopilotSettings` (`ApiKey`, `Model`, `BaseUrl`, `MaxOutputTokens`, `PerAttemptTimeoutSeconds`, `TotalTimeoutSeconds`, `MaxRetries`).
   - Requests strict structured JSON output via schema constraints matching the internal AI draft schema (intent-only location fields; no `PlaceId`/coordinates/fuel cost).
   - **Single Schema-Correction Attempt:** If Gemini returns HTTP 200 with malformed JSON or schema-violating structure, executes **at most 1** corrective follow-up request passing the validation errors back to Gemini; if still invalid, throws `CopilotInvalidOutputException` → HTTP `422`.
2. **`GooglePlacesResolutionService`:**
   - Registered via `services.AddHttpClient<IPlaceResolutionService, GooglePlacesResolutionService>()`.
   - Uses `GooglePlacesSettings:ServerApiKey` (configured in GCP with **API restrictions** to Places API (New) / Routes API, *not* HTTP referrer restrictions).
   - Executes Places Text Search / Place Details with field masks (`places.id`, `places.displayName`, `places.formattedAddress`, `places.location`) to minimize latency and billing tier.
   - Classifies results:
     - Single confident match → `Resolved`
     - Multiple plausible candidates (up to 3) → `Ambiguous` (surfaced in `candidatePlaces` for 1-click user choice)
     - Zero matches or upstream Places failure → `Unresolved` (partial failure recorded in `warnings[]`; generation still succeeds!)
   - Short-lived in-memory caching (`IMemoryCache`, e.g., 15-minute TTL keyed by normalized query) to avoid redundant Places calls during draft refinements.
3. **Database Migration (Lightweight Idempotency Column Only):**
   - Add nullable `ApprovalIdempotencyKey` (`Guid?`) to `Trip` and `Trips` table with a PostgreSQL filtered unique index: `CREATE UNIQUE INDEX ... ON "Trips" ("OwnerUserId", "ApprovalIdempotencyKey") WHERE "ApprovalIdempotencyKey" IS NOT NULL`.
   - Zero draft tables are added.

### 8.3 API Endpoints & Security (`RidePlanner.Api`)
New `CopilotController` (`[Authorize]`, `[ApiController]`, `[Route("api/copilot")]`):

| Endpoint | Request Body | Response | Rate Limit Policy |
|---|---|---|---|
| `POST /api/copilot/drafts/generate` | `GenerateExpeditionDraftRequest` | `200 OK` (`ExpeditionDraftDto`) | `CopilotGenerate` (user-scoped) |
| `POST /api/copilot/drafts/refine` | `RefineExpeditionDraftRequest` | `200 OK` (`ExpeditionDraftDto`) | `CopilotRefine` (user-scoped) |
| `POST /api/copilot/drafts/approve` | `ApproveExpeditionDraftRequest` | `201 Created` (or `200 OK` on idempotent replay) (`TripResponse`) | Standard authenticated limits |
| `GET /api/copilot/status` *(optional lightweight capability check)* | — | `{ "enabled": true/false }` | `[Authorize]` |

- **User-Scoped Rate Limiting:** Unlike anonymous Auth policies (which partition by client IP in [RateLimitingExtensions.cs](file:///d:/Coding/RidePlanner/backend/RidePlanner/RidePlanner.Api/Common/RateLimitingExtensions.cs)), `CopilotGenerate` and `CopilotRefine` partition by authenticated `UserId` (`ClaimTypes.NameIdentifier`), with sensible defaults (e.g., `CopilotGenerate`: 5 req / 5 min; `CopilotRefine`: 15 req / 5 min; `QueueLimit = 0`), returning RFC 7807 `429` with `Retry-After` and `correlationId`.

---

## 9. Resilience, Error Handling, Cost Controls & Telemetry

### 9.1 Handling Gemini Flash `503` High-Demand & Upstream Failures
Informed directly by prior Gemini Flash `503` observations:
1. **Retry Eligibility:**
   - **Retryable (Max 2 retries = up to 3 attempts total):** Upstream `503 Service Unavailable`, `429 Too Many Requests`, transient `502`/`504`, `HttpRequestException`, or socket timeout.
   - **Non-Retryable (Fail immediately, 0 retries):** `400 Bad Request`, `401`/`403` invalid API key/permissions, safety/content block, or caller `CancellationToken` cancelled.
2. **`Retry-After` + Bounded Exponential Backoff with Jitter:**
   - If the upstream response includes a `Retry-After` header, honor it **only if** it fits within the remaining total request deadline; otherwise abort immediately with `503`/`504` rather than hanging the request.
   - Without `Retry-After`, apply bounded exponential backoff + jitter (e.g., `~500ms` then `~1500ms` ± 25% jitter).
3. **Separate Per-Attempt & Total Deadlines:**
   - **Generation:** Per-attempt `15s`, total Copilot orchestration deadline `35s` (covers retries/schema correction + Places resolution).
   - **Refinement:** Per-attempt `12s`, total deadline `30s`.
   - **Approval:** Database transaction timeout only (`10s`), zero AI calls.
4. **Input, Output & Cost Caps:**
   - Prompt max length: `1500` chars; refinement instruction max length: `600` chars.
   - `maxOutputTokens` capped (e.g., `4096` tokens) and stop count bounded (`<= 25` stops).
   - Configuration switch `Copilot:Enabled` (default `false` when `ApiKey` missing or explicitly disabled) allows instant zero-deploy kill-switch via Cloud Run environment variables.
   - **No mandatory startup validation:** `ProductionConfigurationValidator` explicitly skips `Copilot` and `GooglePlaces:ServerApiKey` failure checks so the app boots normally without AI credentials.

### 9.2 RFC 7807 `ProblemDetails` Mapping (`ExceptionHandlingMiddleware`)
Extend [ExceptionHandlingMiddleware.cs](file:///d:/Coding/RidePlanner/backend/RidePlanner/RidePlanner.Api/Middleware/ExceptionHandlingMiddleware.cs) with domain/application-clean Copilot exceptions:

| HTTP Status | Trigger Condition | `ProblemDetails.Title` | Client Behavior |
|---|---|---|---|
| `400 Bad Request` | FluentValidation or `DomainException` on input/draft | `"One or more validation errors occurred."` / `"Bad Request"` | Show field errors; preserve draft/prompt |
| `422 Unprocessable Entity` | AI returned malformed/schema-invalid JSON even after 1 correction retry | `"Unable to Structure Expedition"` | Preserve prompt/draft; offer Retry + Manual Fallback |
| `429 Too Many Requests` | App user rate limit OR upstream provider quota exhaustion | `"Too Many Requests"` | Show `Retry-After` wait message; preserve prompt/draft |
| `503 Service Unavailable` | Gemini `503` high-demand retries exhausted, or `Copilot:Enabled == false` | `"AI Copilot Temporarily Unavailable"` | Preserve prompt/draft; highlight Retry + Manual Creation |
| `504 Gateway Timeout` | Total Copilot orchestration deadline exceeded | `"AI Generation Timed Out"` | Preserve prompt/draft; highlight Retry + Manual Creation |

### 9.3 Privacy-Safe Observability & Telemetry
Structured JSON logs (matching Sprint 14's `X-Correlation-ID` pipeline) emit per Copilot operation:
- `CorrelationId`, `UserId` (hashed or GUID only), `Operation` (`Generate` / `Refine` / `Approve`), `Provider` (`Gemini`), `Model`, `LatencyMs`, `RetryCount`, `SchemaCorrectionAttempted`, `InputTokens`, `OutputTokens`, `PlacesResolvedCount`, `PlacesUnresolvedCount`, `Outcome` (`Success` / `422` / `429` / `503` / `504`).
- **Strict Redaction Rule:** **Never** log API keys, authorization headers, raw user prompts, or sensitive itinerary/lodging details.

---

## 10. Frontend Design & UX Plan (`frontend/src/features/copilot/`)

### 10.1 Entry Points & Manual-First Preservation
- **Landing Page (`LandingPage.tsx`):** Add a secondary/hero **"Plan with AI"** CTA alongside existing manual/cockpit CTAs, plus 3 clickable inspiration chips (e.g., *"5-Day Delhi to Ladakh"*, *"Goa Coastal Escape"*, *"Western Ghats Monsoon Ride"*).
- **Dashboard (`HomePage.tsx`) & Trips Hub (`TripsPage.tsx`):** Provide side-by-side **"Plan with AI"** and **"Manual Expedition"** actions (and update `EmptyState` on `TripsPage` to surface both without hiding `CreateTripDialog`).
- **Dedicated Copilot Route (`/copilot` or `/trips/copilot`):** Protected under `<ProtectedRoute />` inside `MainLayout.tsx`; `/trips/new` (`CreateTripPage`) remains 100% intact for manual creation.

### 10.2 Multi-Stage Copilot UI Flow
1. **Prompt & Context Stage:**
   - Multi-line prompt composer with character counter (`1500` max), quick-start chips, optional date/budget hints, and a read-only pill showing seeded `UserProfile` defaults (currency, vehicle mileage).
   - Graceful disabled banner if `enabled === false` with 1-click link to `/trips/new`.
2. **Loading Stage:**
   - Progress stepper communicating real backend phases (*"Interpreting route intent..."* → *"Verifying stops with Google Places..."* → *"Preparing draft..."*) with cancel support (`AbortController`).
3. **Draft Review & Inline Editing Stage:**
   - **Header & Warnings Banner:** Displays `revision` badge and explicit `warnings[]` (e.g., `PLACE_AMBIGUOUS`, `PLACE_UNRESOLVED`, `FUEL_PENDING`).
   - **Trip Metadata Card:** Editable name, start/end dates, description, currency badge.
   - **Itinerary Stops Editor:** Day-grouped stop cards with category selector, dates, notes, reorder/delete, and Place status badges:
     - `Resolved`: Green GPS verified badge with `formattedAddress` and map preview.
     - `Ambiguous`: Shows up to 3 `candidatePlaces` as 1-click selection chips, plus existing [PlaceAutocomplete.tsx](file:///d:/Coding/RidePlanner/frontend/src/shared/maps/components/PlaceAutocomplete.tsx) for custom lookup.
     - `Unresolved`: Highlighted action card embedding `PlaceAutocomplete` so the rider resolves the stop before approval.
   - **Lodging & Checklist Preview:** Editable accommodation cards (type, dates, cost) and expandable checklist categories/items.
   - **Budget & Deterministic Fuel Split Card:** Clearly renders **RidePlanner Fuel Estimate** (computed from authoritative distance + mileage + fuel price, or explicit *"Pending resolved route"* state) separately from **AI-Suggested Non-Fuel Allocations** (`Accommodation`, `Food`, `TollsAndPermits`, `Miscellaneous`).
   - **Conversational Refinement Bar:** Input box (*"Make Day 2 shorter"*, *"Swap night 3 hotel for a campsite"*) calling `POST /api/copilot/drafts/refine` while keeping manual edits synchronized.
4. **Explicit Approval Gate:**
   - Primary button **"Approve & Create Expedition"** generates/holds a stable `approvalRequestId` (`crypto.randomUUID()`) per draft revision to guarantee idempotency across retries/double-clicks, disables duplicate submissions while `isPending`, invalidates `tripKeys.all`, clears `sessionStorage` draft state, and navigates to `/trips/:tripId`.

### 10.3 `sessionStorage` Recovery, Timeouts & Error Fallback
- **Storage Key:** `rideplanner_copilot_session_v1` in `sessionStorage` storing `{ prompt, draft, approvalRequestId, updatedAt }`.
- **Save Rules:** Saved on prompt edit (debounced), on draft generation/refinement response, and on any inline draft edit.
- **Clear Rules:** Cleared **only** upon explicit *"Discard Draft"* action, successful `Approve` navigation to `/trips/:tripId`, or user logout in [AuthProvider.tsx](file:///d:/Coding/RidePlanner/frontend/src/features/auth/context/AuthProvider.tsx#L156-L171).
- **Per-Request Timeout Override:** Keep `timeout: 15000` in [axios.ts](file:///d:/Coding/RidePlanner/frontend/src/api/axios.ts#L12) untouched; pass `{ timeout: 45000 }` exclusively on `copilotApi.generateDraft` and `copilotApi.refineDraft` (`{ timeout: 20000 }` on `approveDraft`) so client Axios does not abort prematurely before Cloud Run's bounded retry deadline.
- **Failure UX:** Reuses `normalizeApiError` (`ApiError`) and [ErrorState.tsx](file:///d:/Coding/RidePlanner/frontend/src/shared/ui/ErrorState.tsx) patterns. On `422`/`429`/`503`/`504`, preserves the prompt and any existing draft in `sessionStorage` and presents **"Try Again"** + **"Create Manually Instead"** (pre-populating `/trips/new` with draft/prompt title and dates if available).

---

## 11. Implementation Phases

1. **Phase 1 — Contract, Domain Prep & Application Abstractions:**
   - Define `ExpeditionDraftDto`, `IExpeditionDraftGenerator`, `IPlaceResolutionService`, `IRouteDistanceService`, and Copilot exception types.
   - Add `Trip.ApprovalIdempotencyKey` + EF Core migration with filtered unique index.
2. **Phase 2 — Gemini Interactions API Provider:**
   - Implement `GeminiExpeditionDraftGenerator`, `CopilotSettings`, strict JSON schema payload, single schema-correction retry, token caps, and `Copilot:Enabled` optional config.
3. **Phase 3 — Server-Side Google Places & Route Distance Resolution:**
   - Implement `GooglePlacesResolutionService` with separate `GooglePlaces:ServerApiKey`, `IMemoryCache`, `Resolved`/`Ambiguous`/`Unresolved` classification, and deterministic `FuelContext` builder.
4. **Phase 4 — Refinement, Resilience, Rate Limiting & ProblemDetails:**
   - Wire `Generate` and `Refine` MediatR handlers, `Retry-After` + exponential backoff + jitter (max 2 retries), separate deadlines, `CopilotGenerate`/`CopilotRefine` user-scoped rate limiters, `422`/`429`/`503`/`504` `ExceptionHandlingMiddleware` mappings, and privacy-safe logging.
5. **Phase 5 — Atomic Approval & Deterministic Conversion:**
   - Implement `ApproveExpeditionDraftCommand`, FluentValidation tamper checks, idempotency replay check, `TripStopReconciler`, accommodation/budget/checklist/fuel domain integration inside an execution-strategy transaction, and `CopilotController`.
6. **Phase 6 — Frontend Copilot Feature & Recovery UX:**
   - Build `features/copilot/` (API client with per-request timeouts, Zod schemas, `sessionStorage` recovery hook, prompt composer, draft editor, `PlaceAutocomplete` resolution picker, refinement bar, idempotent approval flow), Landing/Dashboard/Trips entry points, and `AuthProvider` logout cleanup.
7. **Phase 7 — Testing, Hardening & Documentation:**
   - Complete backend unit/integration/resilience tests and frontend Vitest suites; update configuration docs and environment variable checklists.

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
- **Places & Fuel Ownership:**
  - Authoritative Places `Resolved`, `Ambiguous` (candidate list), `Unresolved`, and partial-failure drafts (2 resolved + 1 unresolved stop).
  - Any AI-injected `PlaceId`, coordinates, route distance, or fuel cost is ignored/overwritten by server truth.
  - Deterministic fuel estimate matches `TripBudget.CalculateFuelEstimate` and stays separated from non-fuel estimates.
- **Approval, Security & Startup:**
  - No `Trip` row exists in DB after `Generate` or `Refine`—only after `Approve`.
  - Tampered approval payload (invalid stop address, out-of-range coordinates, Fuel in nonFuelEstimates) returns `400` with zero partial DB writes (atomic rollback).
  - Duplicate `Approve` with same `ApprovalRequestId` returns existing `Trip` idempotently; cross-user `ApprovalRequestId` does not leak or collide.
  - Missing `Copilot` / `GooglePlaces:ServerApiKey` credentials do **not** block startup; manual `POST /api/trips` regression tests continue passing 100%.

### 12.2 Frontend Automated Tests (`Vitest`)
- Prompt submission, loading state, and `422`/`429`/`503`/`504` error normalization preserving prompt and draft.
- 1-click **"Retry"** and **"Create Manually Instead"** fallback navigation.
- Inline editing of trip metadata, stops, lodging, non-fuel budget items, and checklists.
- Unresolved/ambiguous stop resolution via mocked `PlaceAutocomplete` / candidate selection before approval.
- Conversational refinement updating `revision` while preserving UX state.
- `sessionStorage` recovery across simulated unmount/remount (refresh) and guaranteed cleanup on approval and `AuthProvider.logout()`.
- Duplicate approval submission prevention (`isPending` lock + stable `approvalRequestId`).
- Manual trip creation (`CreateTripDialog` / `CreateTripPage`) regression tests remain green.

---

## 13. Decisions to Validate Before & During Implementation

The following external/environment details are explicitly flagged as **decisions to validate** rather than assumed facts:
1. **Gemini Interactions API Model & Free-Tier Quota Verification:** Confirm the exact Gemini Interactions API endpoint version, supported JSON-schema strictness flags, and current free-tier RPM/TPM limits for the active project key before setting production rate-limit and timeout constants.
2. **Server-Side Route Distance Source (`IRouteDistanceService`):** Confirm whether Cloud Run will enable the server-side **Google Routes API** on `GooglePlaces:ServerApiKey` to compute `authoritativeRouteDistanceKm` during `Generate`/`Refine`, or whether `Generate` returns `FuelContext.Status = PendingRoute` and delegates driving route calculation to the existing browser `routeService.ts` before `Approve` / Fuel Calculator invocation.
3. **Transactional Execution Strategy with EF Core InMemory:** Verify that `ApproveExpeditionDraftCommandHandler` uses an execution strategy / transaction pattern compatible with both Neon PostgreSQL (`NpgsqlRetryingExecutionStrategy`) and the InMemory provider used in `CustomWebApplicationFactory` integration tests.
4. **Vercel Proxy Timeout Alignment:** Verify Vercel's serverless/edge rewrite timeout ceiling for `/api/*` rewrites to Cloud Run so backend total Copilot deadlines (`30s`–`35s`) never collide with an earlier edge proxy timeout.

---

## 14. Sprint Definition of Done (Acceptance Criteria)

Sprint 15 is **DONE** when all criteria below are verified:
1. **Structured Generation & Versioned Validation:** Natural-language prompts generate valid `ExpeditionDraft` v1.0 JSON via `IExpeditionDraftGenerator` (`GeminiExpeditionDraftGenerator`) with strict server-side schema validation and at most 1 correction retry.
2. **Authoritative Places Resolution:** All AI-suggested stops are resolved server-side via `IPlaceResolutionService` using a dedicated server API key; unresolved/ambiguous stops are flagged cleanly and partial resolutions succeed.
3. **Interactive Review, Editing & Refinement:** Riders can review and manually edit every draft section, resolve flagged stops via `PlaceAutocomplete`, and optionally refine drafts conversationally; `generate → review → approve` works independently of refinement.
4. **Explicit Approval & Zero Unapproved Persistence:** No `Trip` or child record is written to PostgreSQL until explicit approval; client-submitted approval payloads are fully re-validated, persisted atomically, and idempotent across duplicate submissions.
5. **Deterministic Fuel & Budget Separation:** AI never dictates route distances or fuel costs; fuel calculations reuse RidePlanner's `TripBudget.CalculateFuelEstimate` and `UserProfile` defaults, kept cleanly separated from AI non-fuel allocations.
6. **Resilience, Rate Limits & Graceful Degradation:** Bounded retries (max 2, `Retry-After` + backoff + jitter), strict deadlines, user-scoped rate limits (`429`), RFC 7807 error mappings (`422`/`429`/`503`/`504`), and `sessionStorage` recovery work end-to-end; missing AI credentials do **not** block startup.
7. **Manual Creation Intact:** Existing manual trip creation (`CreateTripDialog`, `CreateTripPage`, `POST /api/trips`) and all existing cockpit workflows remain 100% functional.
8. **Quality Gates & Documentation:** All new and existing backend tests and frontend Vitest tests pass in Release/CI with zero ESLint warnings, privacy-safe telemetry verified, and environment variable / deployment documentation updated.
