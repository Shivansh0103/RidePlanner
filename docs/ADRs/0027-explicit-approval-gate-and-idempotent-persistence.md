# 27. Explicit Approval Gate and Race-Safe Idempotent Trip Persistence

* Status: Approved
* Date: December 2026

## Context

AI proposals must never mutate PostgreSQL silently. Because drafts are client-held and approvals run over potentially flaky mobile networks, duplicate or concurrent approval taps could otherwise create duplicate trips or partial child records.

## Decision

We decided to enforce an **explicit, re-validated, race-safe idempotent approval gate** for all AI-driven persistence:

1. **Explicit Approval Endpoints Only**: No `Trip` or child entity is created or updated until the rider explicitly invokes `POST /api/copilot/drafts/approve` or `POST /api/copilot/trips/{tripId}/apply-edits`. Both support per-item/field validation and synchronous client double-submit locking.
2. **Atomic Unit of Work**: Trip metadata, verified stops (including positional `InsertAfterDisplayOrder` and `ReorderedStops`), accommodations, non-fuel budget estimates, and checklist updates commit together inside one `IUnitOfWork.SaveChangesAsync` transaction.
3. **Database-Enforced Idempotency**: `Trip` includes a nullable `ApprovalIdempotencyKey` (`Guid?`) backed by a filtered PostgreSQL unique index on `(OwnerUserId, ApprovalIdempotencyKey)`. When concurrent duplicate approvals hit PostgreSQL error `23505`, the handler catches the conflict and returns the existing persisted `Trip` for that user and key.
4. **Partial Approval & Fuel Ownership**: On saved-trip chat edits, riders approve or exclude individual items via checkboxes (`ProposedEditsCard`); destructive stop removals display linked-stay cascade warnings; and RidePlanner strictly blocks AI modifications to `Fuel` budget estimates while recomputing authoritative route distance post-commit.

## Consequences

### Positive

- **Zero Unapproved Writes**: AI remains strictly advisory until explicit user consent.
- **Zero Duplicate Trips**: Both sequential retries and concurrent double-clicks return the same `Trip` deterministically.
- **Domain Truth Preserved**: Every persisted record passes FluentValidation, ownership checks, Google Places verification, and RidePlanner's deterministic fuel rules.

### Negative

- Requires one lightweight EF Core migration adding the nullable `ApprovalIdempotencyKey` column and filtered unique index on `Trips`.
- Concurrent `23505` recovery relies on relational PostgreSQL unique-index semantics (not simulated by EF Core InMemory alone).
