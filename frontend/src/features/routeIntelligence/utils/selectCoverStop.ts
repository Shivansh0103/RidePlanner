import type { TripStop } from "@/features/tripStops/types/tripStop";
import { TripStopCategory } from "@/features/tripStops/types/tripStopCategory";

type CoverStopCandidate = Pick<TripStop, "placeId" | "category" | "displayOrder"> & {
  name?: string;
};

function normalizeName(name?: string): string {
  return (name ?? "").trim().toLowerCase();
}

function isSamePlaceAsOrigin(
  stop: CoverStopCandidate,
  origin: CoverStopCandidate
): boolean {
  if (stop.placeId && origin.placeId && stop.placeId === origin.placeId) {
    return true;
  }

  const stopName = normalizeName(stop.name);
  const originName = normalizeName(origin.name);
  return stopName.length > 0 && stopName === originName;
}

/**
 * Selects the hero cover photo stop while skipping the departure origin (and matching
 * return-to-origin stop on round trips) so trips like "Delhi -> Jaipur -> Delhi" or
 * "Delhi -> Leh -> Delhi" showcase Jaipur / Leh instead of Delhi.
 */
export function selectCoverStopPlaceId(stops: CoverStopCandidate[]): string | null {
  const orderedAll = [...stops].sort((a, b) => a.displayOrder - b.displayOrder);
  if (orderedAll.length === 0) {
    return null;
  }

  const origin = orderedAll[0];
  const last = orderedAll[orderedAll.length - 1];

  // Filter to stops with usable PlaceIds, excluding origin & matching return-to-origin on round trips.
  const allWithPlaceId = orderedAll.filter(
    (s): s is CoverStopCandidate & { placeId: string } =>
      Boolean(s.placeId && s.placeId.trim().length > 0)
  );

  if (allWithPlaceId.length === 0) {
    return null;
  }

  const nonOrigin = allWithPlaceId.filter((s, _, arr) => {
    if (s === origin) return false;
    if (orderedAll.length > 2 && s === last && isSamePlaceAsOrigin(s, origin)) {
      return false;
    }
    return arr.length > 1;
  });

  const pool = nonOrigin.length > 0 ? nonOrigin : allWithPlaceId;

  // Prefer the furthest (last) non-origin Destination (e.g. Leh in Delhi -> Manali -> Leh).
  const destinations = pool.filter((s) => s.category === TripStopCategory.Destination);
  if (destinations.length > 0) {
    return destinations[destinations.length - 1].placeId;
  }

  const attraction = pool.find((s) => s.category === TripStopCategory.Attraction);
  if (attraction) return attraction.placeId;

  const checkpoint = pool.find((s) => s.category === TripStopCategory.Checkpoint);
  if (checkpoint) return checkpoint.placeId;

  return pool[pool.length - 1].placeId;
}
