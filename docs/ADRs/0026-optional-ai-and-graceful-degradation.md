# 26. Optional AI Configuration and Graceful Degradation

* Status: Approved
* Date: December 2026

## Context

External LLM APIs experience free-tier quota limits and transient `503` high-demand outages, and local development forks or CI environments should not require paid AI credentials to boot and run RidePlanner.

## Decision

We decided to treat all AI Expedition Copilot configuration as **strictly optional**:

1. **Startup Non-Blocking**: `Copilot:Enabled` defaults to `false`, and `ProductionConfigurationValidator` explicitly does **not** fail startup when `Copilot:Gemini:ApiKey` or `GoogleMapsServer:ApiKey` are missing.
2. **No Paid AI Billing Prerequisite**: Sprint 15 supports Google AI Studio's Free Tier with bounded retries, per-user rate limits (`CopilotGenerate`, `CopilotRefine`, `CopilotDiscuss`), token caps, and graceful disablement via `Copilot:Enabled = false`.
3. **Manual-First Fallback**: Core manual trip creation (`CreateTripDialog`, `CreateTripPage`, `POST /api/trips`) and all Trip Cockpit workflows remain 100% functional during AI outages. When AI calls fail, prompts and drafts are preserved in state/`sessionStorage` alongside clear RFC 7807 messages (`422`/`429`/`503`/`504`) and a 1-click fallback to manual planning.

## Consequences

### Positive

- **Zero Startup Fragility**: Missing or rotated AI keys never take down core RidePlanner.
- **Predictable Cost**: No mandatory paid AI billing and no runaway token consumption.
- **Clean Recovery UX**: Users never lose a typed prompt or edited draft when upstream AI spikes occur.

### Negative

- UI components must check `/api/copilot/status` and handle disabled/unavailable states cleanly.
- Changing `Copilot__Enabled` in Cloud Run creates a new revision rather than toggling in-process without restart.
