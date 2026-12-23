# 24. Provider-Agnostic AI Abstractions with Gemini Interactions API

* Status: Approved
* Date: December 2026

## Context

Directly coupling MediatR command handlers to vendor-specific Gemini HTTP payloads would make prompt tuning, deterministic testing, resilience logic, and future provider switching invasive. Prior experiments against Gemini Flash also showed periodic HTTP `503` high-demand spikes that require clean failover without polluting the Application layer.

## Decision

We decided to isolate AI orchestration behind provider-agnostic abstractions in `RidePlanner.Application` and start with a single Gemini adapter in `RidePlanner.Infrastructure`:

1. **Clean Architecture Interfaces**: Define `IExpeditionDraftGenerator` (structured `GenerateAsync` / `RefineAsync`) and `IExpeditionPlanAdvisor` (`DiscussAsync`) in `RidePlanner.Application` using RidePlanner-owned request/response records.
2. **Gemini Interactions API Adapter**: Implement `GeminiExpeditionDraftGenerator` in `RidePlanner.Infrastructure` using standard .NET `HttpClient` and `System.Text.Json` against `/v1beta/interactions` with strict JSON Schema output, `store = false`, and `thinking_level: "low"` by default.
3. **Resilience & Failover Inside Infrastructure**: Enforce bounded retries (`Retry-After` + exponential backoff + jitter), separate per-attempt/total deadlines, single schema-correction retry, round-robin rotation across `Model` → `FallbackModel` → `FallbackModels` (`gemini-3.5-flash-lite` ↔ `gemini-3.6-flash`), and a singleton in-memory `GeminiModelCooldownTracker` circuit breaker.
4. **Single Provider in Sprint 15**: Implement Gemini only for Sprint 15; keep interfaces ready to add a secondary free/paid provider (such as Groq) later without modifying Domain, Application, or Frontend layers.

## Consequences

### Positive

- **Clean Isolation**: Zero vendor SDK types leak into Domain or Application.
- **High Testability**: Application handlers test deterministically against fake interfaces; Infrastructure tests run offline with queued `HttpMessageHandler` stubs and `CopilotPromptEvalTests` fixtures.
- **Spike Resilience**: Round-robin failover and 60s model cooldown absorb transient `503`/`429` bursts gracefully.

### Negative

- Free-tier quotas, model names, and API availability on Google AI Studio remain external dependencies that can shift over time.
- Privacy terms on free tiers differ from paid tiers, so telemetry and prompts avoid unnecessary sensitive data.
