import { describe, expect, it } from "vitest";

import {
  computeDayRouteSummaries,
  deriveDayNumber,
  formatShortDistance,
  formatShortDuration,
  getDayColor,
  getStopCategoryStyle,
  sliceRouteByLegs,
} from "../utils/mapRouteUtils";

describe("mapRouteUtils", () => {
  it("computes day numbers relative to trip start date", () => {
    expect(deriveDayNumber("2026-06-15", "2026-06-15")).toBe(1);
    expect(deriveDayNumber("2026-06-17", "2026-06-15")).toBe(3);
    expect(deriveDayNumber("2026-06-14", "2026-06-15")).toBe(1);
  });

  it("slices a continuous route path into ordered per-leg segments colored by destination day", () => {
    const path = [
      { latitude: 28.6, longitude: 77.2 },
      { latitude: 29.5, longitude: 77.1 },
      { latitude: 30.7, longitude: 76.8 }, // near stop 2
      { latitude: 31.6, longitude: 76.9 },
      { latitude: 32.2, longitude: 77.2 }, // stop 3
    ];
    const stops = [
      { id: "s1", latitude: 28.6, longitude: 77.2, dayNumber: 1 },
      { id: "s2", latitude: 30.7, longitude: 76.8, dayNumber: 1 },
      { id: "s3", latitude: 32.2, longitude: 77.2, dayNumber: 2 },
    ];

    const segments = sliceRouteByLegs(path, stops);
    expect(segments).toHaveLength(2);
    expect(segments[0].startStopId).toBe("s1");
    expect(segments[0].endStopId).toBe("s2");
    expect(segments[0].dayNumber).toBe(1);
    expect(segments[0].path).toHaveLength(3);

    expect(segments[1].startStopId).toBe("s2");
    expect(segments[1].endStopId).toBe("s3");
    expect(segments[1].dayNumber).toBe(2);
    expect(segments[1].path).toHaveLength(3);
  });

  it("aggregates daily distance and saddle-time summaries from route legs", () => {
    const stops = [
      { id: "s1", latitude: 28.6, longitude: 77.2, dayNumber: 1 },
      { id: "s2", latitude: 30.7, longitude: 76.8, dayNumber: 1 },
      { id: "s3", latitude: 32.2, longitude: 77.2, dayNumber: 2 },
    ];
    const legs = [
      { startStopId: "s1", endStopId: "s2", distanceMeters: 250000, durationMillis: 18000000 },
      { startStopId: "s2", endStopId: "s3", distanceMeters: 284000, durationMillis: 22500000 },
    ];

    const summaries = computeDayRouteSummaries(stops, legs);
    expect(summaries).toEqual([
      { dayNumber: 1, distanceMeters: 250000, durationMillis: 18000000, stopCount: 2 },
      { dayNumber: 2, distanceMeters: 284000, durationMillis: 22500000, stopCount: 1 },
    ]);
  });

  it("formats distance, duration, day colors, and stop category styles", () => {
    expect(formatShortDistance(284000, "Kilometers")).toBe("284 km");
    expect(formatShortDistance(16093.44, "Miles")).toBe("10.0 mi");
    expect(formatShortDuration(22500000)).toBe("6h 15m");
    expect(formatShortDuration(3600000)).toBe("1h");
    expect(formatShortDuration(1800000)).toBe("30m");
    expect(getDayColor(1)).toBe("#6366f1");
    expect(getDayColor(9)).toBe("#6366f1");
    expect(getStopCategoryStyle(2).label).toBe("Fuel");
  });
});
