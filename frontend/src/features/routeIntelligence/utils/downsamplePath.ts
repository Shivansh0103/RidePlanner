import type { Coordinates, MapStop } from "@/shared/maps";

import type { ElevationPointInput } from "../types/routeIntelligence";

const EARTH_RADIUS_KM = 6371;

function toRadians(degrees: number): number {
  return (degrees * Math.PI) / 180;
}

export function haversineKm(
  lat1: number,
  lon1: number,
  lat2: number,
  lon2: number
): number {
  const dLat = toRadians(lat2 - lat1);
  const dLon = toRadians(lon2 - lon1);
  const a =
    Math.sin(dLat / 2) * Math.sin(dLat / 2) +
    Math.cos(toRadians(lat1)) *
      Math.cos(toRadians(lat2)) *
      Math.sin(dLon / 2) *
      Math.sin(dLon / 2);
  return EARTH_RADIUS_KM * (2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a)));
}

/**
 * Evenly downsamples a driving route polyline to at most `maxPoints` samples while
 * computing cumulative distance from start and pinning each stop to its nearest sample.
 */
export function downsampleRoutePath(
  path: Coordinates[],
  stops: MapStop[],
  maxPoints = 96
): ElevationPointInput[] {
  const cleanPath = path.filter(
    (p): p is { latitude: number; longitude: number } =>
      p.latitude !== null && p.longitude !== null
  );

  if (cleanPath.length < 2) {
    return stops
      .filter(
        (s): s is MapStop & { latitude: number; longitude: number } =>
          s.latitude !== null && s.longitude !== null
      )
      .slice(0, maxPoints)
      .map((s) => ({
        latitude: s.latitude,
        longitude: s.longitude,
        stopId: s.id,
        label: s.name ?? null,
      }));
  }

  // Compute cumulative distance along full-resolution path first for accuracy.
  const cumulativeKm: number[] = [0];
  for (let i = 1; i < cleanPath.length; i++) {
    cumulativeKm.push(
      cumulativeKm[i - 1] +
        haversineKm(
          cleanPath[i - 1].latitude,
          cleanPath[i - 1].longitude,
          cleanPath[i].latitude,
          cleanPath[i].longitude
        )
    );
  }

  const targetCount = Math.min(cleanPath.length, Math.max(2, maxPoints));
  const selectedIndices = new Set<number>([0, cleanPath.length - 1]);

  // Pin each stop's nearest path vertex so stop labels/markers align precisely.
  const stopVertexMap = new Map<number, MapStop>();
  for (const stop of stops) {
    if (stop.latitude === null || stop.longitude === null) continue;
    let bestIdx = 0;
    let bestSq = Infinity;
    for (let i = 0; i < cleanPath.length; i++) {
      const dLat = cleanPath[i].latitude - stop.latitude;
      const dLng = cleanPath[i].longitude - stop.longitude;
      const sq = dLat * dLat + dLng * dLng;
      if (sq < bestSq) {
        bestSq = sq;
        bestIdx = i;
      }
    }
    selectedIndices.add(bestIdx);
    if (!stopVertexMap.has(bestIdx)) {
      stopVertexMap.set(bestIdx, stop);
    }
  }

  // Fill remaining budget evenly across the route path.
  if (selectedIndices.size < targetCount) {
    const step = (cleanPath.length - 1) / (targetCount - 1);
    for (let k = 0; k < targetCount && selectedIndices.size < targetCount; k++) {
      selectedIndices.add(Math.round(k * step));
    }
  }

  return Array.from(selectedIndices)
    .sort((a, b) => a - b)
    .slice(0, 100)
    .map((idx) => {
      const pt = cleanPath[idx];
      const stop = stopVertexMap.get(idx);
      return {
        latitude: Number(pt.latitude.toFixed(5)),
        longitude: Number(pt.longitude.toFixed(5)),
        distanceFromStartKm: Number(cumulativeKm[idx].toFixed(2)),
        stopId: stop?.id ?? null,
        label: stop?.name ?? null,
      };
    });
}
