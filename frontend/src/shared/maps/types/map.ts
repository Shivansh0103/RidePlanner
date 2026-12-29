export type MapLayerType = "roadmap" | "terrain" | "hybrid";

export interface MapStop {
  id: string;
  latitude: number | null;
  longitude: number | null;
  name?: string;
  formattedAddress?: string;
  placeId?: string | null;
  category?: number;
  arrivalDate?: string;
  departureDate?: string;
  dayNumber?: number;
  displayOrder?: number;
  notes?: string | null;
}

export interface MapStopWeatherHint {
  tempMinC: number | null;
  tempMaxC: number | null;
  conditionLabel: string | null;
  weatherCode: number | null;
  precipitationProbabilityPct: number | null;
  hasHazard?: boolean;
  source?: string;
  sunrise?: string | null;
  sunset?: string | null;
  daylightMinutes?: number | null;
}

export interface MapElevationCursor {
  latitude: number;
  longitude: number;
  elevationMeters: number;
  distanceFromStartKm: number;
}

export interface DayRouteSummary {
  dayNumber: number;
  distanceMeters: number;
  durationMillis: number;
  stopCount: number;
}
