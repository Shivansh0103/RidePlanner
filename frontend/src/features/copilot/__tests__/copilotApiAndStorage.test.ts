import { act, renderHook } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { apiClient } from "@/api/axios";

import {
  applyProposedTripEdits,
  approveExpeditionDraft,
  COPILOT_APPLY_EDITS_TIMEOUT_MS,
  COPILOT_APPROVE_TIMEOUT_MS,
  COPILOT_DISCUSS_TIMEOUT_MS,
  COPILOT_GENERATE_TIMEOUT_MS,
  COPILOT_REFINE_TIMEOUT_MS,
  discussExpeditionPlan,
  generateExpeditionDraft,
  refineExpeditionDraft,
} from "../api/copilotApi";
import { useCopilotSession } from "../hooks/useCopilotSession";
import {
  draftMetadataSchema,
  generatePromptSchema,
  refineInstructionSchema,
} from "../schemas/copilotSchemas";
import type { ExpeditionDraftDto } from "../types/copilot";
import {
  clearCopilotSession,
  COPILOT_SESSION_STORAGE_KEY,
  loadCopilotSession,
  saveCopilotSession,
} from "../utils/copilotStorage";

function createSampleDraft(): ExpeditionDraftDto {
  return {
    schemaVersion: "1.0",
    draftId: "d3f1c8a2-7b4e-4c91-9e2a-1a2b3c4d5e6f",
    revision: 1,
    metadata: {
      name: "Delhi to Ladakh",
      description: "5-day motorcycle ride",
      startDate: "2026-06-15",
      endDate: "2026-06-19",
      currencyCode: "INR",
      travelStyle: "AdventureMotorcycle",
    },
    stops: [
      {
        draftStopKey: "stop-1",
        sequence: 1,
        dayNumber: 1,
        name: "New Delhi",
        searchQuery: "India Gate, New Delhi",
        approximateLocation: "New Delhi",
        category: "Checkpoint",
        arrivalDate: "2026-06-15",
        departureDate: "2026-06-15",
        notes: null,
        resolutionStatus: "Resolved",
        resolvedPlace: {
          placeId: "ChIJ_Delhi",
          displayName: "India Gate",
          formattedAddress: "Kartavya Path, New Delhi",
          latitude: 28.6129,
          longitude: 77.2295,
        },
        candidatePlaces: [],
      },
    ],
    accommodations: [],
    budgetAllocations: {
      targetBudget: 25000,
      nonFuelEstimates: [
        { category: "Food", name: "Meals", estimatedAmount: 4000 },
      ],
    },
    fuelContext: {
      status: "PendingRoute",
      authoritativeRouteDistanceKm: null,
      vehicleMileageKmPerLitre: 30,
      fuelPricePerLitre: 100,
      estimatedFuelLitres: null,
      estimatedFuelCost: null,
      notes: "Pending route",
    },
    checklist: { categories: [] },
    resolutionStatus: {
      overall: "Resolved",
      resolvedStopCount: 1,
      ambiguousStopCount: 0,
      unresolvedStopCount: 0,
    },
    warnings: [],
  };
}

describe("Copilot API timeouts, Zod schemas & sessionStorage recovery", () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  it("keeps global apiClient timeout at 15000ms and overrides per-request on copilot operations", async () => {
    expect(apiClient.defaults.timeout).toBe(15000);

    const postSpy = vi
      .spyOn(apiClient, "post")
      .mockResolvedValue({ data: createSampleDraft() } as never);

    await generateExpeditionDraft({ prompt: "Plan a 5-day ride to Ladakh" });
    expect(postSpy).toHaveBeenLastCalledWith(
      "/copilot/drafts/generate",
      { prompt: "Plan a 5-day ride to Ladakh" },
      expect.objectContaining({ timeout: COPILOT_GENERATE_TIMEOUT_MS })
    );

    const draft = createSampleDraft();
    await refineExpeditionDraft({
      currentDraft: draft,
      instruction: "Add a rest day",
    });
    expect(postSpy).toHaveBeenLastCalledWith(
      "/copilot/drafts/refine",
      { currentDraft: draft, instruction: "Add a rest day" },
      expect.objectContaining({ timeout: COPILOT_REFINE_TIMEOUT_MS })
    );

    await approveExpeditionDraft({
      approvalRequestId: "req-123",
      draft,
    });
    expect(postSpy).toHaveBeenLastCalledWith(
      "/copilot/drafts/approve",
      { approvalRequestId: "req-123", draft },
      expect.objectContaining({ timeout: COPILOT_APPROVE_TIMEOUT_MS })
    );

    await discussExpeditionPlan({
      message: "Are 2 days enough?",
      history: [],
    });
    expect(postSpy).toHaveBeenLastCalledWith(
      "/copilot/discuss",
      { message: "Are 2 days enough?", history: [] },
      expect.objectContaining({ timeout: COPILOT_DISCUSS_TIMEOUT_MS })
    );

    await applyProposedTripEdits("trip-123", {
      proposedEdits: {
        tripId: "trip-123",
        summary: "Add checklist",
        checklistItemsToAdd: [
          { categoryName: "Gear", title: "Rain liner", isRequired: true },
        ],
      },
    });
    expect(postSpy).toHaveBeenLastCalledWith(
      "/copilot/trips/trip-123/apply-edits",
      expect.objectContaining({
        proposedEdits: expect.objectContaining({ tripId: "trip-123" }),
      }),
      expect.objectContaining({ timeout: COPILOT_APPLY_EDITS_TIMEOUT_MS })
    );
  });

  it("saves, loads, guards schema version, and clears sessionStorage safely", () => {
    const draft = createSampleDraft();
    saveCopilotSession({
      prompt: "Delhi to Ladakh",
      draft,
      approvalRequestId: "app-1",
      updatedAt: "2026-06-01T00:00:00.000Z",
    });

    const loaded = loadCopilotSession();
    expect(loaded?.prompt).toBe("Delhi to Ladakh");
    expect(loaded?.draft?.draftId).toBe(draft.draftId);
    expect(loaded?.approvalRequestId).toBe("app-1");

    // Corrupt JSON does not throw
    sessionStorage.setItem(COPILOT_SESSION_STORAGE_KEY, "{bad json");
    expect(loadCopilotSession()).toBeNull();

    // Incompatible schemaVersion ignores stale draft while preserving prompt
    sessionStorage.setItem(
      COPILOT_SESSION_STORAGE_KEY,
      JSON.stringify({
        prompt: "Keep my prompt",
        draft: { ...draft, schemaVersion: "9.9" },
        approvalRequestId: "app-2",
        updatedAt: "2026-06-01T00:00:00.000Z",
      })
    );
    const downgraded = loadCopilotSession();
    expect(downgraded?.prompt).toBe("Keep my prompt");
    expect(downgraded?.draft).toBeNull();

    clearCopilotSession();
    expect(loadCopilotSession()).toBeNull();
  });

  it("preserves prompt & draft across simulated refresh and keeps approvalRequestId stable until edited", () => {
    const sampleDraft = createSampleDraft();

    const { result, unmount } = renderHook(() => useCopilotSession());
    act(() => {
      result.current.setPrompt("5-day ride from Delhi to Ladakh");
      result.current.setDraft(sampleDraft);
    });

    const initialApprovalId = result.current.approvalRequestId;
    expect(initialApprovalId).toBeTruthy();

    // Simulate page refresh (unmount + remount)
    unmount();

    const { result: remounted } = renderHook(() => useCopilotSession());
    expect(remounted.current.prompt).toBe("5-day ride from Delhi to Ladakh");
    expect(remounted.current.draft?.metadata.name).toBe("Delhi to Ladakh");
    expect(remounted.current.approvalRequestId).toBe(initialApprovalId);

    // Inline edit rotates approvalRequestId so modified content isn't conflated with prior key
    act(() => {
      remounted.current.updateDraft((prev) => ({
        ...prev,
        metadata: { ...prev.metadata, name: "Updated Ladakh Run" },
      }));
    });
    expect(remounted.current.approvalRequestId).not.toBe(initialApprovalId);

    act(() => {
      remounted.current.clearAll();
    });
    expect(loadCopilotSession()).toBeNull();
  });

  it("validates prompt, instruction, and draft metadata schemas", () => {
    expect(generatePromptSchema.safeParse({ prompt: "short" }).success).toBe(false);
    expect(
      generatePromptSchema.safeParse({
        prompt: "Plan a 5-day motorcycle trip from Delhi to Ladakh",
      }).success
    ).toBe(true);

    expect(refineInstructionSchema.safeParse({ instruction: "hi" }).success).toBe(false);
    expect(
      refineInstructionSchema.safeParse({ instruction: "Make day 2 shorter" }).success
    ).toBe(true);

    expect(
      draftMetadataSchema.safeParse({
        name: "Ladakh",
        description: null,
        startDate: "2026-06-20",
        endDate: "2026-06-15",
      }).success
    ).toBe(false);
  });
});
