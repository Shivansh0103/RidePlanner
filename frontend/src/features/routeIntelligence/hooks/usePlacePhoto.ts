import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";

import { apiClient } from "@/api/axios";

import { getPlacePhotosList, type PhotoWidth } from "../api/routeIntelligenceApi";
import { routeIntelligenceKeys } from "./useTripWeather";

export interface PlacePhotoBlobData {
  blob: Blob;
  attributionText: string | null;
  attributionUri: string | null;
}

function safeDecodeHeader(value: string | undefined): string | null {
  if (!value) return null;
  try {
    return decodeURIComponent(value);
  } catch {
    return value;
  }
}

async function fetchPlacePhotoBlob(
  placeId: string,
  maxWidth: PhotoWidth,
  photoIndex: number,
  signal?: AbortSignal
): Promise<PlacePhotoBlobData | null> {
  const response = await apiClient.get<Blob>(
    `/places/${encodeURIComponent(placeId)}/photo`,
    {
      params: { maxWidth, index: photoIndex },
      responseType: "blob",
      signal,
    }
  );

  if (response.status === 204 || !response.data || response.data.size === 0) {
    return null;
  }

  const headers = response.headers as Record<string, string | undefined>;
  return {
    blob: response.data,
    attributionText: safeDecodeHeader(headers["x-photo-attribution"]),
    attributionUri: safeDecodeHeader(headers["x-photo-attribution-uri"]),
  };
}

export function usePlacePhotosList(
  placeId: string | null | undefined,
  enabled = true
) {
  const normalizedId = placeId?.trim() ?? "";
  return useQuery({
    queryKey: routeIntelligenceKeys.photoList(normalizedId),
    queryFn: ({ signal }) => getPlacePhotosList(normalizedId, 6, signal),
    enabled: Boolean(normalizedId) && enabled,
    staleTime: 6 * 60 * 60 * 1000,
    gcTime: 6 * 60 * 60 * 1000,
    retry: 0,
  });
}

/**
 * Fetches an authenticated ephemeral Google Places photo blob cached by TanStack Query,
 * while creating and revoking a per-consumer Object URL so shared cache entries never break.
 */
export function usePlacePhoto(
  placeId: string | null | undefined,
  maxWidth: PhotoWidth = 640,
  enabled = true,
  photoIndex = 0
) {
  const normalizedId = placeId?.trim() ?? "";
  const query = useQuery({
    queryKey: routeIntelligenceKeys.photo(normalizedId, maxWidth, photoIndex),
    queryFn: ({ signal }) => fetchPlacePhotoBlob(normalizedId, maxWidth, photoIndex, signal),
    enabled: Boolean(normalizedId) && enabled,
    staleTime: 6 * 60 * 60 * 1000, // 6 hours (matches backend cache TTL)
    gcTime: 6 * 60 * 60 * 1000,
    retry: 0,
  });

  const blob = query.data?.blob ?? null;
  const [urlEntry, setUrlEntry] = useState<{ blob: Blob; url: string } | null>(null);

  useEffect(() => {
    if (!blob) {
      return;
    }

    const url = URL.createObjectURL(blob);
    let cancelled = false;
    queueMicrotask(() => {
      if (!cancelled) {
        setUrlEntry({ blob, url });
      }
    });

    return () => {
      cancelled = true;
      URL.revokeObjectURL(url);
    };
  }, [blob]);

  const objectUrl = blob && urlEntry?.blob === blob ? urlEntry.url : null;

  return {
    imageUrl: objectUrl,
    attributionText: query.data?.attributionText ?? null,
    attributionUri: query.data?.attributionUri ?? null,
    isLoading: query.isLoading,
  };
}
