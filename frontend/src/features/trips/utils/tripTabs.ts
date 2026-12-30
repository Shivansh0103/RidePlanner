export const HUB_KEYS = [
  "overview",
  "route",
  "stays",
  "budget",
  "prepare",
  "journal",
] as const;

export type HubKey = (typeof HUB_KEYS)[number];

export const PREPARE_SECTION_KEYS = [
  "readiness",
  "checklist",
  "documents",
  "contacts",
] as const;

export type PrepareSectionKey = (typeof PREPARE_SECTION_KEYS)[number];

export const JOURNAL_SECTION_KEYS = ["summary", "memories"] as const;

export type JournalSectionKey = (typeof JOURNAL_SECTION_KEYS)[number];

export type ResolvedTripTab =
  | { hub: "overview" }
  | { hub: "route" }
  | { hub: "stays" }
  | { hub: "budget" }
  | { hub: "prepare"; section: PrepareSectionKey }
  | { hub: "journal"; section: JournalSectionKey };

const PREPARE_SET = new Set<string>(PREPARE_SECTION_KEYS);
const JOURNAL_SET = new Set<string>(JOURNAL_SECTION_KEYS);

/**
 * Resolves both new 6-hub query params (?tab=prepare&section=checklist) and legacy
 * flat 10-tab query params (?tab=checklist, ?tab=itinerary, ?tab=accommodation, etc.).
 */
export function resolveTripTabState(
  tabParam: string | null,
  sectionParam?: string | null,
  tripStatus?: string
): ResolvedTripTab {
  if (!tabParam) {
    if (tripStatus === "Completed") {
      return { hub: "journal", section: "summary" };
    }
    return { hub: "overview" };
  }

  switch (tabParam) {
    case "overview":
      return { hub: "overview" };
    case "route":
    case "itinerary":
      return { hub: "route" };
    case "stays":
    case "accommodation":
      return { hub: "stays" };
    case "budget":
      return { hub: "budget" };
    case "prepare": {
      const section =
        sectionParam && PREPARE_SET.has(sectionParam)
          ? (sectionParam as PrepareSectionKey)
          : "readiness";
      return { hub: "prepare", section };
    }
    case "journal": {
      const section =
        sectionParam && JOURNAL_SET.has(sectionParam)
          ? (sectionParam as JournalSectionKey)
          : "summary";
      return { hub: "journal", section };
    }
    default:
      if (PREPARE_SET.has(tabParam)) {
        return { hub: "prepare", section: tabParam as PrepareSectionKey };
      }
      if (JOURNAL_SET.has(tabParam)) {
        return { hub: "journal", section: tabParam as JournalSectionKey };
      }
      return { hub: "overview" };
  }
}

export function buildTripTabParams(
  hub: HubKey,
  section?: PrepareSectionKey | JournalSectionKey
): Record<string, string> {
  if (hub === "prepare") {
    return { tab: "prepare", section: section ?? "readiness" };
  }
  if (hub === "journal") {
    return { tab: "journal", section: section ?? "summary" };
  }
  return { tab: hub };
}
