import { describe, expect, it } from "vitest";

import { buildTripTabParams, resolveTripTabState } from "../utils/tripTabs";

describe("tripTabs", () => {
  it("defaults to overview for planning/active trips and journal summary for completed trips", () => {
    expect(resolveTripTabState(null)).toEqual({ hub: "overview" });
    expect(resolveTripTabState(null, null, "Planning")).toEqual({ hub: "overview" });
    expect(resolveTripTabState(null, null, "Active")).toEqual({ hub: "overview" });
    expect(resolveTripTabState(null, null, "Completed")).toEqual({
      hub: "journal",
      section: "summary",
    });
  });

  it("maps all 6 canonical hub tabs and sub-sections", () => {
    expect(resolveTripTabState("overview")).toEqual({ hub: "overview" });
    expect(resolveTripTabState("route")).toEqual({ hub: "route" });
    expect(resolveTripTabState("stays")).toEqual({ hub: "stays" });
    expect(resolveTripTabState("budget")).toEqual({ hub: "budget" });
    expect(resolveTripTabState("prepare")).toEqual({ hub: "prepare", section: "readiness" });
    expect(resolveTripTabState("prepare", "documents")).toEqual({
      hub: "prepare",
      section: "documents",
    });
    expect(resolveTripTabState("journal", "memories")).toEqual({
      hub: "journal",
      section: "memories",
    });
  });

  it("maps legacy 10-tab query params cleanly without breaking deep links", () => {
    expect(resolveTripTabState("itinerary")).toEqual({ hub: "route" });
    expect(resolveTripTabState("accommodation")).toEqual({ hub: "stays" });
    expect(resolveTripTabState("readiness")).toEqual({ hub: "prepare", section: "readiness" });
    expect(resolveTripTabState("checklist")).toEqual({ hub: "prepare", section: "checklist" });
    expect(resolveTripTabState("documents")).toEqual({ hub: "prepare", section: "documents" });
    expect(resolveTripTabState("contacts")).toEqual({ hub: "prepare", section: "contacts" });
    expect(resolveTripTabState("summary")).toEqual({ hub: "journal", section: "summary" });
    expect(resolveTripTabState("memories")).toEqual({ hub: "journal", section: "memories" });
  });

  it("falls back safely on unknown tab or section values", () => {
    expect(resolveTripTabState("bogus")).toEqual({ hub: "overview" });
    expect(resolveTripTabState("prepare", "invalid")).toEqual({
      hub: "prepare",
      section: "readiness",
    });
    expect(resolveTripTabState("journal", "invalid")).toEqual({
      hub: "journal",
      section: "summary",
    });
  });

  it("builds canonical URL query param objects", () => {
    expect(buildTripTabParams("route")).toEqual({ tab: "route" });
    expect(buildTripTabParams("prepare", "contacts")).toEqual({
      tab: "prepare",
      section: "contacts",
    });
    expect(buildTripTabParams("journal", "memories")).toEqual({
      tab: "journal",
      section: "memories",
    });
  });
});
