import { useQuery } from "@tanstack/react-query";

import { getTripElevation } from "../api/routeIntelligenceApi";
import type { ElevationPointInput } from "../types/routeIntelligence";
import { routeIntelligenceKeys } from "./useTripWeather";

export function useTripElevation(
  tripId: string,
  pathPoints: ElevationPointInput[] | undefined,
  pathSignature: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: routeIntelligenceKeys.elevation(tripId, pathSignature),
    queryFn: ({ signal }) => getTripElevation(tripId, pathPoints, signal),
    enabled: Boolean(tripId) && enabled,
    staleTime: 24 * 60 * 60 * 1000, // 24 hours — terrain doesn't change
    gcTime: 24 * 60 * 60 * 1000,
    retry: 1,
  });
}
