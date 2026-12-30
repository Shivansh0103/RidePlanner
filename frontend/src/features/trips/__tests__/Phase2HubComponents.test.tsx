import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import GettingStartedStrip from "../components/hubs/GettingStartedStrip";
import RouteConditionsDrawer from "../components/hubs/RouteConditionsDrawer";

describe("Phase 2 hub components", () => {
  it("keeps RouteConditionsDrawer collapsed by default with summary and expands on click", async () => {
    const user = userEvent.setup();

    render(
      <RouteConditionsDrawer
        tempSummary="8° – 25°C"
        peakElevationText="3,978 m"
        alertCount={2}
        hasAmsRisk
        hasData
      >
        <div>Detailed weather matrix content</div>
      </RouteConditionsDrawer>
    );

    expect(screen.getByText("8° – 25°C · Peak 3,978 m")).toBeInTheDocument();
    expect(screen.getByText("AMS & 2 alerts")).toBeInTheDocument();
    expect(screen.queryByText("Detailed weather matrix content")).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /Weather & Elevation/i }));
    expect(screen.getByText("Detailed weather matrix content")).toBeInTheDocument();
  });

  it("renders GettingStartedStrip 3 steps and fires callbacks", async () => {
    const user = userEvent.setup();
    const onAddStops = vi.fn();
    const onPlanWithAi = vi.fn();
    const onOpenStays = vi.fn();
    const onOpenChecklist = vi.fn();

    render(
      <GettingStartedStrip
        onAddStops={onAddStops}
        onPlanWithAi={onPlanWithAi}
        onOpenStays={onOpenStays}
        onOpenChecklist={onOpenChecklist}
      />
    );

    await user.click(screen.getByRole("button", { name: "Add stops" }));
    await user.click(screen.getByRole("button", { name: "AI Copilot" }));
    await user.click(screen.getByRole("button", { name: /Open Stays/i }));
    await user.click(screen.getByRole("button", { name: /Open Checklist/i }));

    expect(onAddStops).toHaveBeenCalledTimes(1);
    expect(onPlanWithAi).toHaveBeenCalledTimes(1);
    expect(onOpenStays).toHaveBeenCalledTimes(1);
    expect(onOpenChecklist).toHaveBeenCalledTimes(1);
  });
});
