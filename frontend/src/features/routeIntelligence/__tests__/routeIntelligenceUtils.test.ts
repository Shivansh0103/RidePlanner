import { describe, expect, it } from "vitest";

import { TripStopCategory } from "@/features/tripStops/types/tripStopCategory";

import {
  formatDaylightWindow,
  formatElevationValue,
  isTightAgainstSunset,
} from "../utils/dailyRouteStats";
import { downsampleRoutePath } from "../utils/downsamplePath";
import { selectCoverStopPlaceId } from "../utils/selectCoverStop";

describe("routeIntelligence utils", () => {
  it("downsamples long paths to maxPoints while keeping start, end, and stop pins", () => {
    const path = Array.from({ length: 250 }, (_, i) => ({
      latitude: 32.0 + i * 0.01,
      longitude: 77.0 + i * 0.005,
    }));
    const stops = [
      { id: "s1", name: "Start", latitude: 32.0, longitude: 77.0 },
      { id: "s2", name: "Mid", latitude: 33.25, longitude: 77.625 },
      { id: "s3", name: "End", latitude: 34.49, longitude: 78.245 },
    ];

    const sampled = downsampleRoutePath(path, stops, 60);
    expect(sampled.length).toBeLessThanOrEqual(60);
    expect(sampled[0].distanceFromStartKm).toBe(0);
    expect(sampled.some((p) => p.stopId === "s2" && p.label === "Mid")).toBe(true);
    expect(sampled[sampled.length - 1].distanceFromStartKm!).toBeGreaterThan(0);
  });

  it("formats daylight windows and detects tight sunset margins", () => {
    expect(formatDaylightWindow("2026-06-15T05:20", "2026-06-15T19:25", 845)).toBe(
      "05:20 – 19:25 (14h 5m)"
    );
    expect(isTightAgainstSunset(8 * 60 * 60 * 1000, 600)).toBe(true); // 480 / 600 = 0.8
    expect(isTightAgainstSunset(5 * 60 * 60 * 1000, 600)).toBe(false); // 300 / 600 = 0.5
    expect(formatElevationValue(3000, "Kilometers")).toBe("3,000 m");
    expect(formatElevationValue(1000, "Miles")).toBe("3,281 ft");
  });

  it("skips origin and final stop (on 3+ stop trips) when selecting cover photo", () => {
    // Round trip with different start/end landmark names: Delhi -> Jaipur -> Connaught Place
    expect(
      selectCoverStopPlaceId([
        { name: "India Gate, New Delhi", placeId: "delhi-1", category: TripStopCategory.Destination, displayOrder: 1 },
        { name: "Jaipur", placeId: "jaipur-1", category: TripStopCategory.Destination, displayOrder: 2 },
        { name: "Connaught Place, New Delhi", placeId: "delhi-cp", category: TripStopCategory.Destination, displayOrder: 3 },
      ])
    ).toBe("jaipur-1");

    // 3+ stop one-way or round trip: skips first & last, picks furthest middle Destination
    expect(
      selectCoverStopPlaceId([
        { name: "Delhi", placeId: "delhi-1", category: TripStopCategory.Destination, displayOrder: 1 },
        { name: "Manali", placeId: "manali-1", category: TripStopCategory.Destination, displayOrder: 2 },
        { name: "Baralacha La", placeId: "pass-1", category: TripStopCategory.Checkpoint, displayOrder: 3 },
        { name: "Leh", placeId: "leh-1", category: TripStopCategory.Destination, displayOrder: 4 },
        { name: "Delhi Airport", placeId: "delhi-2", category: TripStopCategory.Destination, displayOrder: 5 },
      ])
    ).toBe("leh-1");

    // 2-stop one-way trip: skips origin, picks destination
    expect(
      selectCoverStopPlaceId([
        { name: "Delhi", placeId: "delhi-1", category: TripStopCategory.Destination, displayOrder: 1 },
        { name: "Jaipur Hotel", placeId: "hotel-1", category: TripStopCategory.Hotel, displayOrder: 2 },
      ])
    ).toBe("hotel-1");

    // Falls back to Attraction in middle stops when no middle Destination exists
    expect(
      selectCoverStopPlaceId([
        { name: "Delhi", placeId: "delhi-1", category: TripStopCategory.Destination, displayOrder: 1 },
        { name: "Rohtang Pass", placeId: "attr-1", category: TripStopCategory.Attraction, displayOrder: 2 },
        { name: "Home", placeId: "home-1", category: TripStopCategory.Destination, displayOrder: 3 },
      ])
    ).toBe("attr-1");

    // Single-stop trip still uses that stop
    expect(
      selectCoverStopPlaceId([
        { name: "Jaipur", placeId: "jaipur-1", category: TripStopCategory.Destination, displayOrder: 1 },
      ])
    ).toBe("jaipur-1");

    expect(
      selectCoverStopPlaceId([
        { placeId: null, category: TripStopCategory.Destination, displayOrder: 1 },
      ])
    ).toBeNull();
  });
});
