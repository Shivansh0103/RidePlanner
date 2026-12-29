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

export interface PlacePhotoInfo {
  index: number;
  widthPx: number | null;
  heightPx: number | null;
  attributionText: string | null;
  attributionUri: string | null;
}

export interface PlacePhotosListResponse {
  placeId: string;
  count: number;
  photos: PlacePhotoInfo[];
}

export async function getPlacePhotosList(
  placeId: string,
  maxPhotos = 6,
  signal?: AbortSignal
): Promise<PlacePhotosListResponse> {
  const response = await apiClient.get<PlacePhotosListResponse>(
    `/places/${encodeURIComponent(placeId)}/photos`,
    { params: { maxPhotos }, signal }
  );
  return response.data;
}

export async function fetchPlacePhoto(
  placeId: string,
  maxWidth: PhotoWidth = 640,
  photoIndex = 0,
  signal?: AbortSignal
): Promise<PlacePhotoResult | null> {
  const response = await apiClient.get<Blob>(
    `/places/${encodeURIComponent(placeId)}/photo`,
    {
      params: { maxWidth, index: photoIndex },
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
