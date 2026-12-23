import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { ApiError } from "@/api/types";
import type { Trip } from "@/features/trips/types/trip";

import * as copilotApi from "../api/copilotApi";
import CopilotPage from "../pages/CopilotPage";
import type { ExpeditionDraftDto } from "../types/copilot";
import { COPILOT_SESSION_STORAGE_KEY } from "../utils/copilotStorage";

vi.mock("@/features/profile", () => ({
  useProfile: () => ({
    data: {
      preferredCurrencyCode: "INR",
      distanceUnit: "Kilometers",
      defaultVehicleName: "Himalayan 450",
      defaultFuelEfficiencyKmPerLitre: 30,
    },
  }),
}));

vi.mock("@/shared/maps", () => ({
  PlaceAutocomplete: ({
    label,
    onPlaceSelected,
  }: {
    label?: string;
    onPlaceSelected: (place: unknown) => void;
  }) => (
    <div>
      <button
        type="button"
        onClick={() =>
          onPlaceSelected({
            placeId: "ChIJ_ManualSelected",
            displayName: "Manual Selected Place",
            formattedAddress: "Manual Verified Address, India",
            coordinates: { latitude: 32.25, longitude: 77.19 },
          })
        }
      >
        {label || "Mock PlaceAutocomplete"}
      </button>
    </div>
  ),
}));

function createDraft(overrides?: Partial<ExpeditionDraftDto>): ExpeditionDraftDto {
  return {
    schemaVersion: "1.0",
    draftId: "11111111-1111-1111-1111-111111111111",
    revision: 1,
    metadata: {
      name: "Delhi to Ladakh Run",
      description: "5-day mountain motorcycle ride",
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
        name: "Delhi Start",
        searchQuery: "India Gate",
        approximateLocation: "New Delhi",
        category: "Checkpoint",
        arrivalDate: "2026-06-15",
        departureDate: "2026-06-15",
        notes: "Early start",
        resolutionStatus: "Resolved",
        resolvedPlace: {
          placeId: "ChIJ_Delhi",
          displayName: "India Gate",
          formattedAddress: "Kartavya Path, New Delhi, India",
          latitude: 28.6129,
          longitude: 77.2295,
        },
        candidatePlaces: [],
      },
      {
        draftStopKey: "stop-2",
        sequence: 2,
        dayNumber: 2,
        name: "Sarchu Camp",
        searchQuery: "Sarchu Camp",
        approximateLocation: "Himachal Pradesh",
        category: "Hotel",
        arrivalDate: "2026-06-16",
        departureDate: "2026-06-17",
        notes: null,
        resolutionStatus: "Ambiguous",
        resolvedPlace: null,
        candidatePlaces: [
          {
            placeId: "ChIJ_Sarchu1",
            displayName: "Sarchu Eco Camp",
            formattedAddress: "Leh-Manali Hwy, Sarchu",
            latitude: 32.905,
            longitude: 77.584,
          },
        ],
      },
    ],
    accommodations: [],
    budgetAllocations: {
      targetBudget: 25000,
      nonFuelEstimates: [
        { category: "Food", name: "Meals", estimatedAmount: 4500 },
      ],
    },
    fuelContext: {
      status: "PendingRoute",
      authoritativeRouteDistanceKm: null,
      vehicleMileageKmPerLitre: 30,
      fuelPricePerLitre: 100,
      estimatedFuelLitres: null,
      estimatedFuelCost: null,
      notes: "Confirm ambiguous stops to calculate route distance.",
    },
    checklist: {
      categories: [
        {
          name: "High Altitude",
          items: [{ title: "Thermal layers", isRequired: true }],
        },
      ],
    },
    resolutionStatus: {
      overall: "Partial",
      resolvedStopCount: 1,
      ambiguousStopCount: 1,
      unresolvedStopCount: 0,
    },
    warnings: [
      {
        code: "PLACE_AMBIGUOUS",
        targetKey: "stop-2",
        message: "Multiple matches found for Sarchu Camp.",
      },
    ],
    ...overrides,
  };
}

function renderCopilotPage() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={["/copilot"]}>
        <Routes>
          <Route path="/copilot" element={<CopilotPage />} />
          <Route path="/trips/new" element={<div>Manual Create Page</div>} />
          <Route path="/trips/:tripId" element={<div>Trip Details Cockpit</div>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>
  );
}

describe("CopilotPage end-to-end flow", () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  it("shows disabled notice with manual fallback when Copilot is disabled", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: false,
    });

    renderCopilotPage();

    await waitFor(() => {
      expect(
        screen.getByText(/currently disabled or unconfigured/i)
      ).toBeInTheDocument();
    });

    expect(
      screen.getByRole("button", { name: /generate expedition draft/i })
    ).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: /create manually instead/i }));
    expect(screen.getByText("Manual Create Page")).toBeInTheDocument();
  });

  it("preserves prompt on 503 failure and supports retry and manual fallback", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    vi.spyOn(copilotApi, "generateExpeditionDraft").mockRejectedValue(
      new ApiError({
        message: "AI provider is experiencing high demand.",
        status: 503,
        title: "AI Copilot Temporarily Unavailable",
      })
    );

    renderCopilotPage();

    await waitFor(() => {
      expect(
        screen.getByRole("button", { name: /generate expedition draft/i })
      ).toBeEnabled();
    });

    const input = screen.getByLabelText(/expedition prompt/i);
    fireEvent.change(input, {
      target: { value: "5-day motorcycle ride from Delhi to Ladakh" },
    });

    fireEvent.click(
      screen.getByRole("button", { name: /generate expedition draft/i })
    );

    await waitFor(() => {
      expect(
        screen.getByText(/experiencing high demand/i)
      ).toBeInTheDocument();
    });

    // Prompt preserved in input and sessionStorage
    expect(screen.getByLabelText(/expedition prompt/i)).toHaveValue(
      "5-day motorcycle ride from Delhi to Ladakh"
    );
    expect(
      sessionStorage.getItem(COPILOT_SESSION_STORAGE_KEY)
    ).toContain("5-day motorcycle ride from Delhi to Ladakh");

    expect(screen.getByRole("button", { name: /try again/i })).toBeInTheDocument();
    expect(
      screen.getAllByRole("button", { name: /create manually instead/i }).length
    ).toBeGreaterThanOrEqual(1);
  });

  it("resolves ambiguous stop, refines draft, approves idempotently without duplicate submits, and navigates", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });

    const initialDraft = createDraft();
    const refinedDraft = createDraft({
      revision: 2,
      metadata: {
        ...initialDraft.metadata,
        name: "Refined Ladakh Run",
      },
    });

    vi.spyOn(copilotApi, "generateExpeditionDraft").mockResolvedValue(
      initialDraft
    );
    vi.spyOn(copilotApi, "refineExpeditionDraft").mockResolvedValue(
      refinedDraft
    );

    let resolveApprove: ((trip: Trip) => void) | null = null;
    const approveSpy = vi
      .spyOn(copilotApi, "approveExpeditionDraft")
      .mockImplementation(
        () =>
          new Promise<Trip>((resolve) => {
            resolveApprove = resolve;
          })
      );

    renderCopilotPage();

    await waitFor(() => {
      expect(
        screen.getByRole("button", { name: /generate expedition draft/i })
      ).toBeEnabled();
    });

    fireEvent.change(screen.getByLabelText(/expedition prompt/i), {
      target: { value: "5-day motorcycle ride from Delhi to Ladakh" },
    });
    fireEvent.click(
      screen.getByRole("button", { name: /generate expedition draft/i })
    );

    await waitFor(() => {
      expect(screen.getByText(/^DRAFT v1$/)).toBeInTheDocument();
    });

    // Approval blocked while stop-2 is Ambiguous
    expect(
      screen.getByRole("button", { name: /approve & create expedition/i })
    ).toBeDisabled();
    expect(screen.getByText(/Pending Authoritative Route/i)).toBeInTheDocument();

    // Refine draft
    fireEvent.change(
      screen.getByPlaceholderText(/Make Day 2 shorter/i),
      { target: { value: "Rename trip to Refined Ladakh Run" } }
    );
    fireEvent.click(screen.getByRole("button", { name: /refine draft/i }));

    await waitFor(() => {
      expect(screen.getByText(/^DRAFT v2$/)).toBeInTheDocument();
    });

    // Resolve ambiguous stop using candidate chip
    fireEvent.click(
      screen.getByText(/Sarchu Eco Camp — Leh-Manali Hwy, Sarchu/i)
    );

    const approveBtn = screen.getByRole("button", {
      name: /approve & create expedition/i,
    });
    expect(approveBtn).toBeEnabled();

    // Double click while pending -> only 1 API call fired
    fireEvent.click(approveBtn);
    fireEvent.click(approveBtn);

    await waitFor(() => {
      expect(approveSpy).toHaveBeenCalledTimes(1);
    });

    resolveApprove!({
      id: "trip-created-999",
      name: "Refined Ladakh Run",
      description: "5-day mountain motorcycle ride",
      startDate: "2026-06-15",
      endDate: "2026-06-19",
      status: "Planning",
      createdAt: "2026-06-01T00:00:00Z",
      updatedAt: "2026-06-01T00:00:00Z",
    });

    await waitFor(() => {
      expect(screen.getByText("Trip Details Cockpit")).toBeInTheDocument();
    });

    expect(sessionStorage.getItem(COPILOT_SESSION_STORAGE_KEY)).toBeNull();
  }, 15000);

  it("supports advisory plan chat before generating and applies suggested prompt", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    const discussSpy = vi
      .spyOn(copilotApi, "discussExpeditionPlan")
      .mockResolvedValue({
        reply: "2 days covers ~560 km round trip cleanly if you leave by 6 AM.",
        suggestedAction: "Start at 6 AM with a breakfast stop in Neemrana.",
        suggestedActionKind: "Prompt",
      });

    renderCopilotPage();

    await waitFor(() => {
      expect(
        screen.getByLabelText(/discuss plan with copilot/i)
      ).toBeEnabled();
    });

    fireEvent.change(screen.getByLabelText(/discuss plan with copilot/i), {
      target: { value: "Are 2 days enough for Delhi to Jaipur?" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ask ai/i }));

    await waitFor(() => {
      expect(screen.getByText(/560 km round trip/i)).toBeInTheDocument();
    });
    expect(discussSpy).toHaveBeenCalledTimes(1);

    fireEvent.click(
      screen.getByRole("button", { name: /use in expedition prompt/i })
    );

    expect(screen.getByLabelText(/expedition prompt/i)).toHaveValue(
      "Start at 6 AM with a breakfast stop in Neemrana."
    );
    expect(
      sessionStorage.getItem(COPILOT_SESSION_STORAGE_KEY)
    ).toContain("Are 2 days enough for Delhi to Jaipur?");
  }, 10000);
});
