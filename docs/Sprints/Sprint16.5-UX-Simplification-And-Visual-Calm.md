# Sprint 16.5 — UX Simplification, Tab Consolidation & Visual Calm

**Status:** Planned  
**Sprint:** 16.5  
**Version Target:** v0.16.5  
**Theme:** Frontend-only progressive disclosure, 10 → 6 tab consolidation, humanized travel copy, visual calm, and optional wide-zoom map pin polish  
**Prerequisites:** [Sprint 16 — Route Intelligence & Visual Immersion](./Sprint16-Route-Intelligence-And-Visual-Immersion.md) (Merged to `main` at `75da91c`)

---

## 1. Sprint Goal

Keep **100% of RidePlanner's existing capabilities**, while stripping away visual noise and cognitive overload so any first-time rider immediately understands the workspace within 3 seconds.

> **Working Style:** This is a lightweight, iterative UX polish sprint. Exact visual choices (spacing, default collapsed/expanded states, wording, badge restraint) are intentionally flexible — tune and decide as we review each phase live.

---

## 2. Scope & Guardrails

### Strictly Frontend-Only
- Zero backend API changes, zero EF Core / Neon migrations, zero new Cloud Run or Vercel env vars, zero new npm packages.
- All existing `?tab=...` deep links continue working seamlessly.

### Explicitly Out of Scope
- GPX/KML export & 1-click navigation handoff (**Sprint 17**).
- Offline IndexedDB snapshots / PWA (**Sprint 18**).
- Shared expeditions, RBAC, SignalR, group expenses (**Sprints 19–21**).
- Redesigning the public `LandingPage`, Auth flows, or Copilot backend logic.

---

## 3. Why This Sprint Matters (Baseline v0.16.0)

Post-Sprint 16 live review and UX audit (benchmarked against Wanderlog, Roadtrippers, Komoot, Polarsteps, Tripsy, Calimoto, and REVER) surfaced concrete friction points:
1. **Duplicate 20-link navigation with mismatched names:** [MainLayout.tsx](../../frontend/src/layouts/MainLayout.tsx) renders 10 trip links in the sidebar (`Lodging`, `Gear Checklist`, `Safety ICE`, `Debrief Summary`, etc.) while [TripDetailsPage.tsx](../../frontend/src/features/trips/pages/TripDetailsPage.tsx) renders the same 10 tabs horizontally with *different* names (`Accommodation`, `Checklist & Gear`, `Safety & ICE`, `Summary`, etc.). `"All Expeditions"` also appears 3 times on screen, and the sidebar brand still displays `"v1.0 Technical"`.
2. **Repeated telemetry across surfaces:** weather, elevation, and photo widgets currently appear across Overview strip, Overview map, Overview timeline, Itinerary map popover, Elevation chart, List/Timeline stop cards, and the Weather Matrix card simultaneously.
3. **Dense, inconsistent terminology:** labels mix *Trips*, *Expeditions*, *Missions*, and *Cockpit* alongside sci-fi jargon (*Tactical Navigation Display*, *PLANNING / PRE-FLIGHT*, *ACTIVE / IN-FLIGHT*, *MISSION PHASE*, *No Expeditions in Ledger*).
4. **Same UI for every trip state & empty trips:** `Planning`, `Active`, and `Completed` trips all open to the identical planning view; empty trips show multiple disconnected empty boxes; and [TimelineDay.tsx](../../frontend/src/features/tripStops/components/TimelineDay.tsx) expands every day of long multi-day trips by default.
5. **Chip & border fatigue:** routine metadata (dates, counts, daylight windows, normal elevation) uses bordered pills and nested `glass-panel` + `neo-convex` cards, making real alerts harder to spot quickly.

---

## 4. Planned Changes (4 Flexible Phases)

### Phase 1 — Single Navigation Home & Tab Consolidation (20 Links → 6 Clear Hubs)
- **Deduplicate Sidebar vs. Top Tabs ([MainLayout.tsx](../../frontend/src/layouts/MainLayout.tsx)):**
  - Keep the sidebar clean and **global-only** (`Dashboard`, `Trips`, `AI Copilot`, `Settings`), removing the 10 mismatched duplicate in-trip sidebar links and redundant `"All Expeditions"` button.
  - Replace the stale `"v1.0 Technical"` subtitle with `"Road Trip Planner"`.
- **Consolidate Top Tabs on [TripDetailsPage.tsx](../../frontend/src/features/trips/pages/TripDetailsPage.tsx) (10 → 6 Clear Hubs):**

| Hub Tab | Contains |
|---|---|
| **Overview** | Hero cover photo, key trip stats, clean map preview, 1-line conditions summary |
| **Route** | Map + Itinerary List/Timeline + collapsible Weather & Elevation panel |
| **Stays** | Accommodation matrix & booking details |
| **Budget** | Target budget, fuel calculator & expense ledger |
| **Prepare** | Segmented sub-pills: `Readiness` · `Checklist` · `Documents` · `Safety & ICE` |
| **Journal** | Segmented sub-pills: `Summary` · `Memories` |

- **Backwards-Compatible Deep Links:**
  - Add a clean helper (`resolveTabState(searchParams)`) so old links across Overview cards, [ReadinessSection.tsx](../../frontend/src/features/readiness/components/ReadinessSection.tsx), and [GlobalCopilotDrawer.tsx](../../frontend/src/features/copilot/components/GlobalCopilotDrawer.tsx) keep working:
    - `?tab=itinerary` → `Route`
    - `?tab=accommodation` → `Stays`
    - `?tab=readiness` / `checklist` / `documents` / `contacts` → `Prepare` + matching sub-pill
    - `?tab=summary` / `memories` → `Journal` + matching sub-pill
  - Add focused Vitest unit tests covering every legacy and new deep-link route.
- **Maintainability:** Extract thin hub wrapper components out of the 1,400+ line `TripDetailsPage.tsx` as tabs are consolidated, and audit/prune verified unused legacy components (`features/trips/components/overview/*`, duplicate `TripSummarySection`).

---

### Phase 2 — Progressive Disclosure & Context-Aware Trip Modes
- **Overview (`TripDetailsPage.tsx`):**
  - Keep calm & scannable: destination hero, crisp core metrics, simple map preview, and a quiet 1-line conditions strip linking into `Route`.
  - Trim duplicate secondary badges/labels on Overview cards.
  - **Calm 3-step Getting Started guide** when a trip has 0 stops (`1. Add stops or Plan with AI → 2. Check stays & fuel → 3. Pack & review alerts`) instead of multiple disconnected empty boxes.
- **Context-Aware Default Experience by Trip Status:**
  - `Planning` → opens **Overview** (calm planning hub).
  - `Active` (`On the Road`) → surfaces a compact **"Today"** quick-action banner on Overview (next stop, weather alert, 1-tap `ICE Call`, `+ Expense`, `+ Memory`).
  - `Completed` → defaults to **Journal → Summary** when opened without an explicit `?tab=...` param.
- **Route (`TripDetailsPage.tsx` + `WeatherMatrixCard.tsx` + `ElevationProfileChart.tsx`):**
  - Keep **Map + Stop List/Timeline** front and center.
  - Tuck full **Weather Matrix & Elevation Profile** behind a clean collapsible toggle bar showing a compact 1-line summary while collapsed (e.g., `8°–25°C · Peak 593 m · 1 alert  ▾ Weather & Elevation`).
  - *(Tune during live review: decide whether trips with active hazards or high altitude `>3,000 m` should auto-expand or just show an amber alert dot on the toggle.)*
- **Multi-Day Timeline & Pacing Bar ([TimelineDay.tsx](../../frontend/src/features/tripStops/components/TimelineDay.tsx)):**
  - Auto-expand the first 2 days (instead of all days on long trips) with a crisp `Expand / Collapse All` toggle.
  - Add a subtle thin **daylight pacing bar** under each day header (`drive time ÷ daylight hours`, calm green → amber) for instant visual feel.
- **Stop Cards (`TripStopCard.tsx`):**
  - Consolidate routine metadata into one quiet inline line (`28 Dec · 8°/25°C · 593 m`) rather than stacking multiple bordered chips.
  - Reserve colored pills strictly for **warnings** (`Freezing`, `Heavy Rain`, `High Wind`, `AMS >3,000 m`) and **primary actions**.
- **Mobile Thumb-Zone Quick Bar (`<md` viewports, Active trips):**
  - Compact bottom bar with 3 tap-friendly actions (`Route` · `+ Expense` · `ICE`).

---

### Phase 3 — Humanized Copy & Visual Calm Pass
Review and simplify copy and nested card borders across:
- [HomePage.tsx](../../frontend/src/shared/pages/HomePage.tsx)
- [TripsPage.tsx](../../frontend/src/features/trips/pages/TripsPage.tsx) & [TripCard.tsx](../../frontend/src/features/trips/components/TripCard.tsx)
- [TripDetailsPage.tsx](../../frontend/src/features/trips/pages/TripDetailsPage.tsx)

Baseline wording direction *(adjust freely as we review)*:

| Current | Proposed |
|---|---|
| `Tactical Navigation Display` | `Route Map` |
| `PLANNING / PRE-FLIGHT` | `Planning` |
| `ACTIVE / IN-FLIGHT` | `On the Road` |
| `COMPLETED / ARCHIVED` | `Completed` |
| `MISSION PHASE` / `LIFECYCLE STATUS` | `Status` |
| `No Expeditions in Ledger` | `No trips yet` |
| `Motorcycle Expeditions & Field Telemetry Hub` | `Plan, route, and track your road trips` |
| `Critical Gear` / `All Expeditions` | `Packing Checklist` / `All Trips` |

Visual hierarchy guidelines:
- Plain muted text + subtle dividers for routine metadata.
- Strong color/contrast reserved for warnings, active states, and primary CTAs (`Start Trip`, `Plan with AI`, `New Trip`).
- Remove redundant double-nested borders where `glass-panel` + `neo-convex` + thick outlines stack unnecessarily.

---

### Phase 4 — Optional Map Pin Polish & QA Closeout
- **Zoom-aware marker sizing** ([StopMarker.tsx](../../frontend/src/shared/maps/components/StopMarker.tsx) / [StopMarkerLayer.tsx](../../frontend/src/shared/maps/StopMarkerLayer.tsx)): render compact dots/smaller pins at wide/country zoom so clustered stops (e.g., around Manali) stay readable while keeping full category icons when zoomed in.
- **Full Dark + Light theme QA** on desktop and mobile viewports (tab bar wrapping/scrolling, sub-pill usability, popover spacing, contrast).
- Update `ChangeLog.md`, `Readme.md`, `Future-Sprints-Roadmap.md`, and `Product Roadmap.md` to `v0.16.5` when complete.

---

## 5. Verification Plan

- **Unit Tests (`Vitest`):** Deep-link tab mapping (legacy `?tab=...` params → hub + sub-pill) and collapsible `Weather & Elevation` summary toggle tests.
- **Regression:** Existing frontend Vitest suite passes cleanly (`npm run test`), ESLint clean (`0` errors in touched files), and `tsc -b && vite build` succeeds.
- **Manual Live Check:** Walk through Home → Trips → Trip Details (every hub & sub-pill) in both Dark and Light themes on desktop and mobile widths.

---

## 6. Definition of Done

1. **One navigation home:** Sidebar is global-only (`Dashboard`, `Trips`, `AI Copilot`, `Settings`), `"v1.0 Technical"` and duplicate `"All Expeditions"` buttons are removed, and `TripDetailsPage` displays **6 clear top-level hubs** (`Overview`, `Route`, `Stays`, `Budget`, `Prepare`, `Journal`) with working backwards-compatible `?tab=...` links.
2. **Progressive disclosure & smart defaults:** Dense telemetry (Weather Matrix & Elevation Profile) sits behind a calm toggle with a live 1-line summary; empty trips show a 3-step Getting Started guide; multi-day timelines default to first 2 days open with `Expand / Collapse All` + daylight pacing bar; and `Active`/`Completed` trips adapt cleanly.
3. **One calm vocabulary:** Jargon-heavy cockpit labels and mixed terms (*Expeditions* / *Missions* / *Cockpit*) are replaced consistently across `MainLayout`, `HomePage`, `TripsPage`, and `TripDetailsPage`.
4. **Visual calm:** Routine chips/borders are toned down so alerts and primary actions stand out immediately in both Dark and Light themes (plus mobile thumb-zone quick actions on active trips).
5. *(Optional)* Wide-zoom map markers scale down cleanly on clustered stops, and verified unused legacy overview/summary duplicates are pruned.
6. All targeted Vitest tests, ESLint checks, and production build pass; docs updated to `v0.16.5`.
