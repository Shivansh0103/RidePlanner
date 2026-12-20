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
});
