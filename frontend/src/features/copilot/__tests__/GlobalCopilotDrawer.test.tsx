import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

import * as copilotApi from "../api/copilotApi";
import { GlobalCopilotDrawer } from "../components/GlobalCopilotDrawer";
import {
  clearCopilotSession,
  COPILOT_DRAWER_STORAGE_KEY,
} from "../utils/copilotStorage";

vi.mock("@/shared/maps", () => ({
  PlaceAutocomplete: ({
    label,
    onPlaceSelected,
  }: {
    label?: string;
    onPlaceSelected: (place: unknown) => void;
  }) => (
    <button
      type="button"
      onClick={() =>
        onPlaceSelected({
          placeId: "ChIJ_ManualSelected",
          displayName: "Manual Selected Place",
          formattedAddress: "Manual Verified Address, India",
          coordinates: { latitude: 27.99, longitude: 76.39 },
        })
      }
    >
      {label || "Mock PlaceAutocomplete"}
    </button>
  ),
}));

function renderDrawerAtRoute(
  initialEntry: string,
  currentTripId: string | null,
  currentTrip: { id: string; name: string; status: string } | null
) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <Routes>
          <Route
            path="*"
            element={
              <>
                <GlobalCopilotDrawer
                  currentTripId={currentTripId}
                  currentTrip={currentTrip}
                />
                <div>Active Page</div>
              </>
            }
          />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>
  );
}

describe("GlobalCopilotDrawer", () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  it("hides the floating button on /copilot page", () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });

    renderDrawerAtRoute("/copilot", null, null);
    expect(
      screen.queryByRole("button", { name: /open ai copilot assistant/i })
    ).not.toBeInTheDocument();
  });

  it("opens contextual drawer on trip cockpit and forwards tripId to discuss endpoint", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    const discussSpy = vi
      .spyOn(copilotApi, "discussExpeditionPlan")
      .mockResolvedValue({
        reply: "You still have 1 required checklist document pending in your Gear Checklist tab.",
        suggestedAction: null,
        suggestedActionKind: null,
      });

    renderDrawerAtRoute("/trips/trip-123", "trip-123", {
      id: "trip-123",
      name: "Jaipur Weekend Ride",
      status: "Planning",
    });

    fireEvent.click(
      screen.getByRole("button", { name: /open ai copilot assistant/i })
    );

    expect(screen.getByText(/Context: Jaipur Weekend Ride/i)).toBeInTheDocument();

    const input = await screen.findByLabelText(/discuss plan with copilot/i);
    fireEvent.change(input, {
      target: { value: "What critical gear am I missing?" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ask ai/i }));

    await waitFor(() => {
      expect(
        screen.getByText(/1 required checklist document pending/i)
      ).toBeInTheDocument();
    });

    expect(discussSpy).toHaveBeenCalledWith(
      expect.objectContaining({
        message: "What critical gear am I missing?",
        tripId: "trip-123",
      }),
      undefined
    );

    expect(
      sessionStorage.getItem(COPILOT_DRAWER_STORAGE_KEY)
    ).toContain("trip:trip-123");

    clearCopilotSession();
    expect(sessionStorage.getItem(COPILOT_DRAWER_STORAGE_KEY)).toBeNull();
  });

  it("renders proposed edits approval card, blocks while stop is ambiguous, and applies after resolving", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    vi.spyOn(copilotApi, "discussExpeditionPlan").mockResolvedValue({
      reply: "I suggest adding a breakfast stop in Neemrana and Rain Liner to your checklist.",
      suggestedAction: null,
      suggestedActionKind: null,
      proposedEdits: {
        tripId: "trip-123",
        summary: "Add Neemrana breakfast stop + Rain Liner",
        metadataUpdate: null,
        stopsToAdd: [
          {
            draftStopKey: "add-stop-1",
            sequence: 1,
            dayNumber: 1,
            name: "Neemrana Breakfast",
            searchQuery: "Highway King Neemrana",
            approximateLocation: "Neemrana",
            category: "Food",
            arrivalDate: "2026-12-26",
            departureDate: "2026-12-26",
            notes: null,
            resolutionStatus: "Ambiguous",
            resolvedPlace: null,
            insertAfterDisplayOrder: 1,
            candidatePlaces: [
              {
                placeId: "ChIJ_Neemrana",
                displayName: "Highway King Neemrana",
                formattedAddress: "NH-48, Neemrana, Rajasthan",
                latitude: 27.9888,
                longitude: 76.3883,
              },
            ],
          },
        ],
        nonFuelEstimatesToAdd: [
          {
            category: "TollsAndPermits",
            name: "Expressway Tolls",
            estimatedAmount: 350,
          },
        ],
        checklistItemsToAdd: [
          { categoryName: "Riding Gear", title: "Rain Liner", isRequired: true },
        ],
      },
    });

    const applySpy = vi
      .spyOn(copilotApi, "applyProposedTripEdits")
      .mockResolvedValue({
        tripId: "trip-123",
        metadataUpdated: false,
        stopsAddedCount: 1,
        budgetEstimatesAddedCount: 1,
        checklistItemsAddedCount: 1,
      });

    renderDrawerAtRoute("/trips/trip-123", "trip-123", {
      id: "trip-123",
      name: "Jaipur Weekend Ride",
      status: "Planning",
    });

    fireEvent.click(
      screen.getByRole("button", { name: /open ai copilot assistant/i })
    );

    const input = await screen.findByLabelText(/discuss plan with copilot/i);
    fireEvent.change(input, {
      target: { value: "Add a breakfast stop in Neemrana and rain liner" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ask ai/i }));

    await waitFor(() => {
      expect(screen.getByText(/PROPOSED TRIP UPDATES/i)).toBeInTheDocument();
    });

    const approveBtn = screen.getByRole("button", {
      name: /approve & apply edits/i,
    });
    expect(approveBtn).toBeDisabled();

    // Select candidate chip to resolve stop
    fireEvent.click(screen.getByText("Highway King Neemrana"));
    expect(approveBtn).toBeEnabled();

    // Double click -> only 1 API call fired
    fireEvent.click(approveBtn);
    fireEvent.click(approveBtn);

    await waitFor(() => {
      expect(applySpy).toHaveBeenCalledTimes(1);
    });

    await waitFor(() => {
      expect(screen.getByText(/APPLIED TO EXPEDITION/i)).toBeInTheDocument();
    });
  }, 10000);

  it("allows partial approval by unchecking an ambiguous stop and applying only selected items", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    vi.spyOn(copilotApi, "discussExpeditionPlan").mockResolvedValue({
      reply: "Here are a few suggested updates.",
      suggestedAction: null,
      suggestedActionKind: null,
      proposedEdits: {
        tripId: "trip-123",
        summary: "Add Neemrana stop + toll budget + Rain Liner",
        metadataUpdate: null,
        stopsToAdd: [
          {
            draftStopKey: "add-stop-1",
            sequence: 1,
            dayNumber: 1,
            name: "Neemrana Breakfast",
            searchQuery: "Highway King Neemrana",
            approximateLocation: "Neemrana",
            category: "Food",
            arrivalDate: "2026-12-26",
            departureDate: "2026-12-26",
            notes: null,
            resolutionStatus: "Ambiguous",
            resolvedPlace: null,
            insertAfterDisplayOrder: 1,
            candidatePlaces: [],
          },
        ],
        nonFuelEstimatesToAdd: [
          {
            category: "TollsAndPermits",
            name: "Expressway Tolls",
            estimatedAmount: 350,
          },
        ],
        checklistItemsToAdd: [
          { categoryName: "Riding Gear", title: "Rain Liner", isRequired: true },
        ],
      },
    });

    const applySpy = vi
      .spyOn(copilotApi, "applyProposedTripEdits")
      .mockResolvedValue({
        tripId: "trip-123",
        metadataUpdated: false,
        stopsAddedCount: 0,
        budgetEstimatesAddedCount: 0,
        checklistItemsAddedCount: 1,
      });

    renderDrawerAtRoute("/trips/trip-123", "trip-123", {
      id: "trip-123",
      name: "Jaipur Weekend Ride",
      status: "Planning",
    });

    fireEvent.click(
      screen.getByRole("button", { name: /open ai copilot assistant/i })
    );

    const input = await screen.findByLabelText(/discuss plan with copilot/i);
    fireEvent.change(input, {
      target: { value: "Suggest stops, budget, and checklist" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ask ai/i }));

    await waitFor(() => {
      expect(screen.getByText(/PROPOSED TRIP UPDATES/i)).toBeInTheDocument();
    });

    // Initially disabled because the ambiguous stop is checked
    expect(
      screen.getByRole("button", { name: /approve & apply edits/i })
    ).toBeDisabled();

    // Uncheck both the ambiguous stop and the toll budget estimate
    fireEvent.click(
      screen.getByRole("checkbox", { name: /include stop neemrana breakfast/i })
    );
    fireEvent.click(
      screen.getByRole("checkbox", {
        name: /include budget estimate expressway tolls/i,
      })
    );

    const partialApproveBtn = screen.getByRole("button", {
      name: /apply selected \(1 of 3\)/i,
    });
    expect(partialApproveBtn).toBeEnabled();

    fireEvent.click(partialApproveBtn);

    await waitFor(() => {
      expect(applySpy).toHaveBeenCalledTimes(1);
    });

    expect(applySpy).toHaveBeenCalledWith(
      "trip-123",
      {
        proposedEdits: expect.objectContaining({
          stopsToAdd: null,
          nonFuelEstimatesToAdd: null,
          checklistItemsToAdd: [
            {
              categoryName: "Riding Gear",
              title: "Rain Liner",
              isRequired: true,
            },
          ],
        }),
      },
      undefined
    );

    await waitFor(() => {
      expect(screen.getByText(/APPLIED TO EXPEDITION/i)).toBeInTheDocument();
    });
    expect(screen.queryByText(/Expressway Tolls/i)).not.toBeInTheDocument();
  }, 10000);

  it("shows destructive linked-stay warning on stop removal and supports update/remove edits", async () => {
    vi.spyOn(copilotApi, "getCopilotStatus").mockResolvedValue({
      enabled: true,
    });
    vi.spyOn(copilotApi, "discussExpeditionPlan").mockResolvedValue({
      reply: "I can remove the extra halt and rename your Jaipur stay.",
      suggestedAction: null,
      suggestedActionKind: null,
      proposedEdits: {
        tripId: "trip-123",
        summary: "Remove old stop + update Jaipur stay",
        stopsToRemove: [
          {
            stopId: "stop-old-1",
            name: "Behror Stop",
            reason: "Too close to Delhi",
            hasLinkedAccommodation: true,
            linkedAccommodationSummary: "Hotel (2026-12-26 to 2026-12-27)",
          },
        ],
        stopsToUpdate: [
          {
            stopId: "stop-jaipur-2",
            originalName: "Jaipur Stop",
            updatedName: "Jaipur Heritage Hotel",
            resolutionStatus: "Resolved",
          },
        ],
      },
    });

    const applySpy = vi
      .spyOn(copilotApi, "applyProposedTripEdits")
      .mockResolvedValue({
        tripId: "trip-123",
        metadataUpdated: false,
        stopsAddedCount: 0,
        budgetEstimatesAddedCount: 0,
        checklistItemsAddedCount: 0,
        stopsUpdatedCount: 1,
        stopsRemovedCount: 1,
        routeChanged: true,
        updatedRouteDistanceKm: 287.4,
      });

    renderDrawerAtRoute("/trips/trip-123", "trip-123", {
      id: "trip-123",
      name: "Jaipur Weekend Ride",
      status: "Planning",
    });

    fireEvent.click(
      screen.getByRole("button", { name: /open ai copilot assistant/i })
    );

    const input = await screen.findByLabelText(/discuss plan with copilot/i);
    fireEvent.change(input, {
      target: { value: "Remove Behror stop and rename Jaipur stop" },
    });
    fireEvent.click(screen.getByRole("button", { name: /ask ai/i }));

    await waitFor(() => {
      expect(screen.getByText(/also removes linked stay/i)).toBeInTheDocument();
    });
    expect(
      screen.getByText(/Jaipur Stop → Jaipur Heritage Hotel/i)
    ).toBeInTheDocument();

    fireEvent.click(
      screen.getByRole("button", { name: /approve & apply edits/i })
    );

    await waitFor(() => {
      expect(applySpy).toHaveBeenCalledTimes(1);
    });
    await waitFor(() => {
      expect(screen.getByText(/now 287\.4 km/i)).toBeInTheDocument();
    });
    expect(
      screen.getByRole("button", { name: /open budget & costs/i })
    ).toBeInTheDocument();
    expect(applySpy).toHaveBeenCalledWith(
      "trip-123",
      {
        proposedEdits: expect.objectContaining({
          stopsToRemove: [
            expect.objectContaining({ stopId: "stop-old-1" }),
          ],
          stopsToUpdate: [
            expect.objectContaining({
              stopId: "stop-jaipur-2",
              updatedName: "Jaipur Heritage Hotel",
            }),
          ],
        }),
      },
      undefined
    );
  }, 10000);
});
