import { ThemeProvider } from "@mui/material";
import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { getAppTheme } from "@/app/theme/theme";
import { ThemeContextProvider } from "@/app/theme/ThemeContext";

import ElevationProfileChart from "../components/ElevationProfileChart";
import type { TripElevationResponse } from "../types/routeIntelligence";

const sampleElevation: TripElevationResponse = {
  tripId: "trip-1",
  isAvailable: true,
  minElevationMeters: 2050,
  maxElevationMeters: 4890,
  totalAscentMeters: 3738,
  totalDescentMeters: 1498,
  maxGradePercent: 10.5,
  peakPoint: {
    latitude: 32.758,
    longitude: 77.429,
    distanceFromStartKm: 90,
    elevationMeters: 4890,
    gradePercent: 8.2,
    stopId: "s2",
    label: "Baralacha La",
  },
  points: [
    {
      latitude: 32.243,
      longitude: 77.189,
      distanceFromStartKm: 0,
      elevationMeters: 2050,
      gradePercent: null,
      stopId: "s1",
      label: "Manali",
    },
    {
      latitude: 32.758,
      longitude: 77.429,
      distanceFromStartKm: 90,
      elevationMeters: 4890,
      gradePercent: 8.2,
      stopId: "s2",
      label: "Baralacha La",
    },
    {
      latitude: 32.905,
      longitude: 77.58,
      distanceFromStartKm: 120,
      elevationMeters: 4290,
      gradePercent: -2.0,
      stopId: "s3",
      label: "Sarchu",
    },
  ],
  highAltitudeZones: [
    {
      startDistanceKm: 40,
      endDistanceKm: 120,
      maxElevationMeters: 4890,
      severity: "Extreme",
    },
  ],
  message: null,
};

describe("ElevationProfileChart", () => {
  it("renders summary metrics, extreme altitude badge, and accessible SVG", () => {
    render(
      <ThemeContextProvider>
        <ThemeProvider theme={getAppTheme("dark")}>
          <ElevationProfileChart elevation={sampleElevation} distanceUnit="Kilometers" />
        </ThemeProvider>
      </ThemeContextProvider>
    );

    expect(screen.getByText("Elevation Profile")).toBeInTheDocument();
    expect(screen.getByText("Extreme Altitude >4,000m")).toBeInTheDocument();
    expect(screen.getByText("+3,738 m")).toBeInTheDocument();
    expect(screen.getByText("-1,498 m")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "Route elevation profile chart" })).toBeInTheDocument();
  });
});
