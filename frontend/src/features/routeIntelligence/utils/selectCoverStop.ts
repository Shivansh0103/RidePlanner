import type { TripStop } from "@/features/tripStops/types/tripStop";
import { TripStopCategory } from "@/features/tripStops/types/tripStopCategory";

/**
 * Smart cover photo priority so trip cards don't default to a home-city origin or fuel stop:
 * Destination -> Attraction -> Checkpoint -> last stop with a PlaceId.
 */
export function selectCoverStopPlaceId(
  stops: Array<Pick<TripStop, "placeId" | "category" | "displayOrder">>
): string | null {
  const withPlaceId = stops
    .filter((s): s is Pick<TripStop, "category" | "displayOrder"> & { placeId: string } =>
      Boolean(s.placeId && s.placeId.trim().length > 0)
    )
    .sort((a, b) => a.displayOrder - b.displayOrder);

  if (withPlaceId.length === 0) {
    return null;
  }

  const destination = withPlaceId.find((s) => s.category === TripStopCategory.Destination);
  if (destination) return destination.placeId;

  const attraction = withPlaceId.find((s) => s.category === TripStopCategory.Attraction);
  if (attraction) return attraction.placeId;

  const checkpoint = withPlaceId.find((s) => s.category === TripStopCategory.Checkpoint);
  if (checkpoint) return checkpoint.placeId;

  return withPlaceId[withPlaceId.length - 1].placeId;
}
