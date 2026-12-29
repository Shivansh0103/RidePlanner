import { useQuery } from "@tanstack/react-query";

import { getTripWeather } from "../api/routeIntelligenceApi";

export const routeIntelligenceKeys = {
  all: ["routeIntelligence"] as const,
  weather: (tripId: string, stopsSignature: string) =>
    ["routeIntelligence", "weather", tripId, stopsSignature] as const,
  elevation: (tripId: string, pathSignature: string) =>
    ["routeIntelligence", "elevation", tripId, pathSignature] as const,
  photo: (placeId: string, maxWidth: number, photoIndex = 0) =>
    ["routeIntelligence", "photo", placeId, maxWidth, photoIndex] as const,
  photoList: (placeId: string) =>
    ["routeIntelligence", "photoList", placeId] as const,
};

export function useTripWeather(
  tripId: string,
  stopsSignature: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: routeIntelligenceKeys.weather(tripId, stopsSignature),
    queryFn: ({ signal }) => getTripWeather(tripId, signal),
    enabled: Boolean(tripId) && enabled,
    staleTime: 30 * 60 * 1000, // 30 minutes
    gcTime: 60 * 60 * 1000,
    retry: 1,
  });
}
