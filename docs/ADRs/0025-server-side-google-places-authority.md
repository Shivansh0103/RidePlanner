# 25. Server-Side Authoritative Google Places Resolution and Verification

* Status: Approved
* Date: December 2026

## Context

LLMs frequently hallucinate Google `PlaceId`s, street addresses, and geographic coordinates. In addition, client-held drafts and chat-proposed edits can be modified or tampered with between proposal generation and approval.

## Decision

We decided that **AI interprets intent; RidePlanner and Google Places own location truth**:

1. **Intent-Only AI Output**: Gemini returns only human-level location intent (`name`, `searchQuery`, `approximateLocation`, `category`, and ordering hint `insertAfterDisplayOrder`). AI-generated `PlaceId`s, addresses, or coordinates are never persisted as authoritative.
2. **Dedicated Server-Side Key**: `GooglePlacesResolutionService` (Places API New) and `GoogleRoutesDistanceService` (Routes API) use a separate server-side, API-restricted `GoogleMapsServer:ApiKey` (distinct from the browser HTTP-referrer key), protected by `IMemoryCache` and per-request timeouts.
3. **Partial Resolution Support**: Stops resolve to `Resolved`, `Ambiguous` (with up to 3 candidate chips), or `Unresolved` so riders can confirm or pick exact locations inline via `PlaceAutocomplete`.
4. **Approval-Time Verification**: Both `/api/copilot/drafts/approve` and `/api/copilot/trips/{tripId}/apply-edits` call `VerifyPlaceByIdAsync` against authoritative Google Places data before persisting any new or relocated stop, overwriting client-submitted addresses and coordinates.

## Consequences

### Positive

- **Zero Hallucinated Locations**: Every saved stop added through Copilot has a server-verified `PlaceId`, formatted address, and coordinates.
- **Tamper Resistance**: Forged coordinates or `PlaceId`s in client approval payloads are rejected or replaced with authoritative Google data.
- **Deterministic Route/Fuel Input**: Verified waypoints feed `GoogleRoutesDistanceService` and RidePlanner's `TripBudget.CalculateFuelEstimate`.

### Negative

- Requires provisioning and restricting a separate server-side Google Maps API key with billing alerts and quotas on GCP.
- Adds bounded server-side Places verification calls during draft generation and final approval.
