import type { TripStop } from "@/features/tripStops/types/tripStop";
import { TripStopCategory } from "@/features/tripStops/types/tripStopCategory";

type CoverStopCandidate = Pick<TripStop, "placeId" | "category" | "displayOrder"> & {
  name?: string;
};

/**
 * Selects the hero cover photo stop by skipping the departure origin — and on trips with
 * 3+ stops, also skipping the final stop (often a return leg home or near-origin landmark).
 * Falls back cleanly if no middle stop carries a PlaceId.
 */
export function selectCoverStopPlaceId(stops: CoverStopCandidate[]): string | null {
  const orderedAll = [...stops].sort((a, b) => a.displayOrder - b.displayOrder);
  if (orderedAll.length === 0) {
    return null;
  }

  const origin = orderedAll[0];
  const last = orderedAll[orderedAll.length - 1];

  const hasPlaceId = (s: CoverStopCandidate): s is CoverStopCandidate & { placeId: string } =>
    Boolean(s.placeId && s.placeId.trim().length > 0);

  const allWithPlaceId = orderedAll.filter(hasPlaceId);
  if (allWithPlaceId.length === 0) {
    return null;
  }

  // Prefer strictly intermediate stops (skip first & last) when 3+ stops exist.
  const middleWithPlaceId =
    orderedAll.length >= 3
      ? allWithPlaceId.filter((s) => s !== origin && s !== last)
      : [];

  const nonOriginWithPlaceId = allWithPlaceId.filter((s) => s !== origin);

  const pool =
    middleWithPlaceId.length > 0
      ? middleWithPlaceId
      : nonOriginWithPlaceId.length > 0
        ? nonOriginWithPlaceId
        : allWithPlaceId;

  // Prefer the furthest Destination in the candidate pool (e.g. Leh in Delhi -> Manali -> Leh -> Delhi).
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
