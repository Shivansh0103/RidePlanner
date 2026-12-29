# Ride Planner - Product Roadmap

## Introduction

The Product Roadmap describes the long-term evolution of Ride Planner from a core trip planning application into a comprehensive road trip planning platform.

Rather than defining fixed release dates or implementation schedules, the roadmap outlines the major milestones in the product's growth. Each milestone builds upon the previous one, gradually expanding the capabilities of Ride Planner while remaining aligned with the Project Vision, Product Scope, and Core Experience.

The roadmap is intended to communicate direction rather than deadlines.

---

## Roadmap Principles

The roadmap is guided by the following principles:

- Deliver meaningful user value with every milestone.
- Build upon a stable and reliable foundation.
- Improve existing experiences before introducing entirely new capabilities.
- Prefer depth over breadth.
- Expand thoughtfully without compromising the product's core purpose.
- Remain flexible as user needs and product understanding evolve.

---

# Product Evolution

Ride Planner is expected to evolve through the following milestones.

---

### Current Project Status

**Version:** v0.16.0 (Route Intelligence & Visual Immersion)

### Completed Sprints (Sprints 0 – 14.5)

- ✅ **Sprint 0** – Project Foundation (.NET & Architecture ADRs)
- ✅ **Sprint 1** – Backend Foundation (Clean Architecture, Repositories, Unit of Work)
- ✅ **Sprint 2** – Frontend Foundation & Trip Management (React, Vite, MUI)
- ✅ **Sprint 3** – Trip Workspace & Navigation (Tab layout, deep-link routing)
- ✅ **Sprint 4** – Places Search & Route Visualization (Google Maps API integration)
- ✅ **Sprint 5** – Itinerary Management & Stops (Stops ordering, day groupings)
- ✅ **Sprint 6** – Trip Planning Intelligence (Target budget, fuel calculator, preparation checklist, overview hub)
- ✅ **Sprint 7** – Accommodation & Stay Planning (Lodging matrix, check-in/out, cost binding)
- ✅ **Sprint 8** – Actual Expense Tracking & Budget vs Actual Analysis (Expense ledger, variance telemetry)
- ✅ **Sprint 9** – Core Trip Polish, Readiness & Trip Lifecycle (Planning/Active/Completed states, 6-category readiness dial, document locker, ICE contacts, printable report, memory journal)
- ✅ **Sprint 10** – Backend Architecture Hardening (CQRS ISender, RFC 7807 ProblemDetails, FluentValidation pipeline, split queries, no-tracking projections, 66+ tests)
- ✅ **Sprint 11** – Frontend Architecture Hardening (TanStack Query cache policies, Zod validation schemas, accessible primitives)
- ✅ **Sprint 12** – Obsidian Velocity UI/UX Overhaul (Dark adventure cockpit aesthetic, Bento grids, HUD telemetry, sticky maps, pass cards, glowing ICE action)
- ✅ **Sprint 13** – Authentication, Multi-Tenancy & User Profiles (ASP.NET Core Identity with Guid keys, dual-token JWT + HttpOnly refresh cookies, user aggregate ownership, user profiles & travel preferences, Google sign-in, authentication rate limiting)
- ✅ **Sprint 14** – Production Readiness & First Cloud Deployment (Vercel React frontend, Google Cloud Run containerized .NET 10 API, Neon managed PostgreSQL, GitHub Actions WIF OIDC CI/CD, 0% canary deploy with jq health smoke tests, persistent Data Protection, forwarded headers)
- ✅ **Sprint 14.5** – Production Polish, Public Landing, Theme System & OAuth Hardening (Public unauthenticated landing page, Obsidian Light/System theme system, Google OAuth reverse-proxy stabilization, Gmail SMTP production transactional email, Neon connection retries, selective CI/CD path-filtering)
- ✅ **Sprint 15** – AI Expedition Copilot & Structured Expedition Generation (Natural-language expedition drafting via Gemini Interactions API with failover & circuit breaker, authoritative server-side Google Places & Routes resolution, deterministic fuel separation, global trip-aware advisory chat & approval-gated edits, race-safe idempotency)
- ✅ **Sprint 16** – Route Intelligence & Visual Immersion (Open-Meteo weather matrix with forecast + Typical Conditions archive & daylight windows, road-sampled SVG elevation profile with AMS zones & live map hover sync, category markers + day-colored legs + Terrain/Satellite map toggle + stop popovers, ephemeral ownership-scoped Google Places photo proxy & multi-photo gallery, smart destination covers)

### Current Roadmap & Future Sprints (Sprints 15 – 23+)

For full execution details, see the dedicated [Future Sprints Roadmap](file:///d:/Coding/RidePlanner/docs/Sprints/Future-Sprints-Roadmap.md).

- 🔒 **Phase 1: Cloud & Multi-Tenancy Foundation** `[COMPLETED]`
  - Sprint 13 — Authentication, Multi-Tenancy & User Profiles `[COMPLETED]`
  - Sprint 14 — DevOps, Dockerization, CI/CD & Production Cloud Launch `[COMPLETED]`
  - Sprint 14.5 — Production Polish, Public Landing, Themes & OAuth Hardening `[COMPLETED]`
- 🤖 **Phase 2: AI Expedition Copilot & Route Intelligence** `[IN PROGRESS]`
  - Sprint 15 — AI Expedition Copilot & Structured Expedition Generation `[COMPLETED]`
  - Sprint 16 — Route Intelligence & Visual Immersion (Weather Matrix, Elevation Profile, Rich Map & Place Photos) `[COMPLETED]`
  - Sprint 16.5 — UX Simplification, Tab Consolidation & Visual Calm `[NEXT ACTIVE]`
- 🧭 **Phase 3: Field Navigation & Off-Grid Expeditions**
  - Sprint 17 — GPX/KML Export & 1-Click Navigation Handoff
  - Sprint 18 — Offline Expedition Mode ("Download for Offline Use")
- 👥 **Phase 4: Expedition Collaboration & Group Finances**
  - Sprint 19 — Shared Expeditions, Roles & Resource Permissions (HTTP)
  - Sprint 20 — Real-Time Collaboration (SignalR WebSockets)
  - Sprint 21 — Group Expenses & Debt Minimization
- 🌍 **Phase 5: Intelligent Automation & Community Ecosystem**
  - Sprint 22 — Receipt OCR Scanner & Adaptive Packing Assistant
  - Sprint 23+ — Community Routes Directory, 1-Click Fork & Expedition Replay

---

## Milestone 1 — Deliver the Core Experience

### Objective

Deliver the complete Core Experience defined in the **Core Experience** document.

The first milestone focuses on enabling travelers to successfully plan and manage an entire road trip using Ride Planner.

### Primary Product Domains

- Trip Management
- Itinerary Management
- Route Planning
- Budget & Expense Management
- Travel Preparation
- Trip Memories

### Primary Personas

- Solo Explorer
- Family Planner

### Success Criteria

Travelers can:

- Create and manage trips.
- Organize itineraries.
- Estimate and track expenses.
- Prepare before departure.
- Complete and archive trips.

The application should provide a complete planning experience without relying on spreadsheets or multiple note-taking applications.

---

## Milestone 2 — Improve the Planning Experience

### Objective

Reduce planning effort while improving organization and convenience.

This milestone introduces supporting capabilities that make planning more efficient without significantly increasing complexity.

### Primary Product Domains

- Accommodation
- Weather
- Notifications
- Templates
- Budget & Expense Management

### Primary Personas

- Family Planner
- Adventure Traveler

### Potential Capabilities

- Accommodation planning
- Weather forecasts
- Smart reminders
- Trip templates
- Improved expense summaries
- Better planning workflows

### Success Criteria

Planning becomes faster, more organized, and requires less manual effort.

---

## Milestone 3 — Enable Collaborative Planning

### Objective

Support travelers planning journeys together.

The focus shifts from individual planning to shared planning experiences.

### Primary Product Domains

- Collaboration
- Budget & Expense Management
- Notifications

### Primary Personas

- Group Organizer

### Potential Capabilities

- Shared trips
- Trip invitations
- Collaborative itinerary editing
- Shared expenses
- Role-based permissions

### Success Criteria

Groups can comfortably plan and manage trips together from a shared workspace.

---

## Milestone 4 — Build a Connected Experience

### Objective

Connect Ride Planner with the travel services users already rely on.

Ride Planner becomes the central hub that organizes information while integrating with specialized platforms.

### Primary Product Domains

- Integrations

### Primary Personas

- All Personas

### Potential Capabilities

- Calendar integration
- Navigation integration
- Cloud storage integration
- Photo library integration
- Booking references
- Import and export

### Success Criteria

Travelers can organize information from multiple services within a single planning experience.

---

## Milestone 5 — Deliver Intelligent Assistance

### Objective

Help travelers make better planning decisions with less effort.

The focus is on providing recommendations and automation while ensuring users remain in control of their trips.

### Primary Product Domains

- Intelligent Assistance

### Primary Personas

- All Personas

### Potential Capabilities

- Personalized recommendations
- Smart itinerary suggestions
- Packing suggestions
- Budget insights
- Route recommendations

### Success Criteria

Planning becomes more efficient through intelligent recommendations without reducing user control.

---

## Milestone 6 — Grow the Platform

### Objective

Expand Ride Planner into a broader ecosystem for road travelers.

The platform begins supporting knowledge sharing, inspiration, and community-driven planning.

### Primary Product Domains

- Community
- Analytics

### Primary Personas

- All Personas

### Potential Capabilities

- Community routes
- Public trips
- Travel inspiration
- Travel achievements
- Personal analytics
- Annual travel summaries

### Success Criteria

Ride Planner evolves beyond a planning application into a platform that travelers continue using before, during, and after every journey.

---

## Long-Term Direction

The long-term ambition is for Ride Planner to become the preferred starting point whenever someone begins planning a road trip.

As the product evolves, every milestone should strengthen the planning experience while preserving the principles of simplicity, practicality, flexibility, and reliability established in the Project Vision.

The roadmap should evolve alongside the product and remain responsive to user feedback, technological advancements, and lessons learned throughout development.

---

## Relationship to Other Product Documents

This roadmap builds upon the product foundation established by the project's documentation.

| Document          | Purpose                                          |
| ----------------- | ------------------------------------------------ |
| Project Vision    | Defines why Ride Planner exists                  |
| Product Scope     | Defines product responsibilities                 |
| Feature Catalogue | Defines product capabilities                     |
| Core Experience   | Defines the minimum complete planning experience |
| User Personas     | Defines who Ride Planner is being built for      |
| Product Roadmap   | Defines how the product evolves over time        |

---

## Notes

This roadmap is a living document.

Milestones, priorities, and capabilities may evolve as Ride Planner grows. The roadmap should always reflect the current direction of the product rather than serving as a fixed implementation schedule or commitment to specific release dates.
