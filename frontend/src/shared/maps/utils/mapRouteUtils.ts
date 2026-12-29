import type { DayRouteSummary, MapStop } from "../types/map";
import type { Coordinates } from "../types/place";
import type { RouteLeg } from "../types/route";

export const DAY_ROUTE_COLORS = [
  "#6366f1", // Day 1 - Electric Indigo
  "#10b981", // Day 2 - Emerald
  "#f59e0b", // Day 3 - Amber
  "#06b6d4", // Day 4 - Cyan
  "#ec4899", // Day 5 - Pink
  "#8b5cf6", // Day 6 - Violet
  "#f97316", // Day 7 - Orange
  "#14b8a6", // Day 8 - Teal
] as const;

export function getDayColor(dayNumber: number): string {
  const index = Math.max(0, (dayNumber - 1)) % DAY_ROUTE_COLORS.length;
  return DAY_ROUTE_COLORS[index];
}

export interface StopCategoryStyle {
  label: string;
  color: string;
}

export const STOP_CATEGORY_STYLES: Record<number, StopCategoryStyle> = {
  0: { label: "Destination", color: "#6366f1" }, // Destination
  1: { label: "Stay", color: "#8b5cf6" }, // Hotel
  2: { label: "Fuel", color: "#f59e0b" }, // Fuel
  3: { label: "Food", color: "#ef4444" }, // Food
  4: { label: "Break", color: "#14b8a6" }, // Break
  5: { label: "Attraction", color: "#10b981" }, // Attraction
  6: { label: "Checkpoint", color: "#3b82f6" }, // Checkpoint
};

export function getStopCategoryStyle(category?: number): StopCategoryStyle {
  if (category === undefined || !(category in STOP_CATEGORY_STYLES)) {
    return { label: "Stop", color: "#6366f1" };
  }
  return STOP_CATEGORY_STYLES[category];
}

export function deriveDayNumber(
  arrivalDate?: string,
  tripStartDate?: string,
  fallbackIndex = 0
): number {
  if (!arrivalDate || !tripStartDate) {
    return fallbackIndex >= 0 ? 1 : 1;
  }

  const startMs = Date.parse(tripStartDate.slice(0, 10));
  const stopMs = Date.parse(arrivalDate.slice(0, 10));
  if (Number.isNaN(startMs) || Number.isNaN(stopMs)) {
    return 1;
  }

  const diffDays = Math.round((stopMs - startMs) / (1000 * 60 * 60 * 24));
  return Math.max(1, diffDays + 1);
}

export interface RouteLegSegment {
  dayNumber: number;
  startStopId: string;
  endStopId: string;
  path: google.maps.LatLngLiteral[];
}

function sqDist(a: Coordinates, b: { lat: number; lng: number }): number {
  const dLat = (a.latitude ?? 0) - b.lat;
  const dLng = (a.longitude ?? 0) - b.lng;
  return dLat * dLat + dLng * dLng;
}

/**
 * Slices a continuous route polyline into per-leg segments by matching each ordered stop
 * to its nearest forward vertex along the path. Zero extra API calls required.
 */
export function sliceRouteByLegs(
  path: Coordinates[],
  stops: MapStop[]
): RouteLegSegment[] {
  const cleanPath = path.filter(
    (p): p is { latitude: number; longitude: number } =>
      p.latitude !== null && p.longitude !== null
  );

  if (cleanPath.length < 2 || stops.length < 2) {
    return [];
  }

  const stopIndices: number[] = new Array(stops.length).fill(0);
  stopIndices[0] = 0;
  stopIndices[stops.length - 1] = cleanPath.length - 1;

  let searchStart = 0;
  for (let s = 1; s < stops.length - 1; s++) {
    const target = {
      lat: stops[s].latitude ?? 0,
      lng: stops[s].longitude ?? 0,
    };
    const remainingStopsAfter = stops.length - 1 - s;
    const searchEnd = Math.max(searchStart, cleanPath.length - 1 - remainingStopsAfter);

    let bestIdx = searchStart;
    let bestDist = Infinity;
    for (let i = searchStart; i <= searchEnd; i++) {
      const d = sqDist(cleanPath[i], target);
      if (d < bestDist) {
        bestDist = d;
        bestIdx = i;
      }
    }

    stopIndices[s] = bestIdx;
    searchStart = bestIdx;
  }

  const segments: RouteLegSegment[] = [];
  for (let s = 0; s < stops.length - 1; s++) {
    const fromIdx = stopIndices[s];
    const toIdx = stopIndices[s + 1];
    if (toIdx <= fromIdx) {
      continue;
    }

    const slice = cleanPath.slice(fromIdx, toIdx + 1).map((pt) => ({
      lat: pt.latitude,
      lng: pt.longitude,
    }));

    const dayNumber = stops[s + 1].dayNumber ?? stops[s].dayNumber ?? 1;
    segments.push({
      dayNumber,
      startStopId: stops[s].id,
      endStopId: stops[s + 1].id,
      path: slice,
    });
  }

  return segments;
}

export function computeDayRouteSummaries(
  stops: MapStop[],
  legs: RouteLeg[]
): DayRouteSummary[] {
  const map = new Map<number, DayRouteSummary>();
  const stopDayMap = new Map<string, number>();

  for (const stop of stops) {
    const day = stop.dayNumber ?? 1;
    stopDayMap.set(stop.id, day);
    const existing = map.get(day);
    if (existing) {
      existing.stopCount += 1;
    } else {
      map.set(day, { dayNumber: day, distanceMeters: 0, durationMillis: 0, stopCount: 1 });
    }
  }

  for (const leg of legs) {
    const day = stopDayMap.get(leg.endStopId) ?? stopDayMap.get(leg.startStopId) ?? 1;
    const existing = map.get(day);
    if (existing) {
      existing.distanceMeters += leg.distanceMeters;
      existing.durationMillis += leg.durationMillis;
    } else {
      map.set(day, {
        dayNumber: day,
        distanceMeters: leg.distanceMeters,
        durationMillis: leg.durationMillis,
        stopCount: 0,
      });
    }
  }

  return Array.from(map.values()).sort((a, b) => a.dayNumber - b.dayNumber);
}

export function formatShortDuration(durationMillis: number): string {
  const totalMinutes = Math.round(durationMillis / 60000);
  if (totalMinutes <= 0) return "";
  const hours = Math.floor(totalMinutes / 60);
  const mins = totalMinutes % 60;
  if (hours === 0) return `${mins}m`;
  if (mins === 0) return `${hours}h`;
  return `${hours}h ${mins}m`;
}

export function formatShortDistance(distanceMeters: number, unit: "Kilometers" | "Miles" = "Kilometers"): string {
  if (distanceMeters <= 0) return "";
  if (unit === "Miles") {
    const miles = distanceMeters / 1609.344;
    return `${miles >= 100 ? Math.round(miles) : miles.toFixed(1)} mi`;
  }
  const km = distanceMeters / 1000;
  return `${km >= 100 ? Math.round(km) : km.toFixed(1)} km`;
}
