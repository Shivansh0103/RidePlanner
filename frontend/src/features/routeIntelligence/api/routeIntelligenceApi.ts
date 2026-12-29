import { apiClient } from "@/api/axios";

import type {
  ElevationPointInput,
  PlacePhotoResult,
  TripElevationResponse,
  TripWeatherResponse,
} from "../types/routeIntelligence";

export async function getTripWeather(
  tripId: string,
  signal?: AbortSignal
): Promise<TripWeatherResponse> {
  const response = await apiClient.get<TripWeatherResponse>(
    `/trips/${tripId}/weather`,
    { signal }
  );
  return response.data;
}

export async function getTripElevation(
  tripId: string,
  pathPoints?: ElevationPointInput[],
  signal?: AbortSignal
): Promise<TripElevationResponse> {
  const response = await apiClient.post<TripElevationResponse>(
    `/trips/${tripId}/elevation`,
    pathPoints && pathPoints.length > 0 ? { pathPoints } : {},
    { signal }
  );
  return response.data;
}

export type PhotoWidth = 400 | 640 | 1000;

function safeDecodeHeader(value: string | undefined): string | null {
  if (!value) return null;
  try {
    return decodeURIComponent(value);
  } catch {
    return value;
  }
}

export async function fetchPlacePhoto(
  placeId: string,
  maxWidth: PhotoWidth = 640,
  signal?: AbortSignal
): Promise<PlacePhotoResult | null> {
  const response = await apiClient.get<Blob>(
    `/places/${encodeURIComponent(placeId)}/photo`,
    {
      params: { maxWidth },
      responseType: "blob",
      signal,
    }
  );

  // Backend returns 204 No Content when unavailable or unconfigured.
  if (response.status === 204 || !response.data || response.data.size === 0) {
    return null;
  }

  const headers = response.headers as Record<string, string | undefined>;
  const attributionText = safeDecodeHeader(headers["x-photo-attribution"]);
  const attributionUri = safeDecodeHeader(headers["x-photo-attribution-uri"]);

  return {
    objectUrl: URL.createObjectURL(response.data),
    attributionText,
    attributionUri,
  };
}
