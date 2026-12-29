export type WeatherDataSource =
  | "Forecast"
  | "TypicalConditions"
  | "Historical"
  | "Unavailable";

export type WeatherHazardCode =
  | "Freezing"
  | "HeavyRain"
  | "HighWind"
  | "SnowOrFog";

export interface TripWeatherStop {
  stopId: string;
  stopName: string;
  date: string;
  source: WeatherDataSource;
  tempMinC: number | null;
  tempMaxC: number | null;
  precipitationProbabilityPct: number | null;
  precipitationMm: number | null;
  maxWindSpeedKmh: number | null;
  weatherCode: number | null;
  conditionLabel: string | null;
  sunrise: string | null;
  sunset: string | null;
  daylightMinutes: number | null;
  hazards: WeatherHazardCode[];
  message: string | null;
}

export interface TripWeatherResponse {
  tripId: string;
  isAvailable: boolean;
  items: TripWeatherStop[];
  warnings: string[];
}

export interface ElevationPointInput {
  latitude: number;
  longitude: number;
  distanceFromStartKm?: number | null;
  stopId?: string | null;
  label?: string | null;
}

export interface ElevationPoint {
  latitude: number;
  longitude: number;
  distanceFromStartKm: number;
  elevationMeters: number;
  gradePercent: number | null;
  stopId: string | null;
  label: string | null;
}

export type AltitudeSeverity = "Moderate" | "Extreme";

export interface AltitudeZone {
  startDistanceKm: number;
  endDistanceKm: number;
  maxElevationMeters: number;
  severity: AltitudeSeverity;
}

export interface TripElevationResponse {
  tripId: string;
  isAvailable: boolean;
  minElevationMeters: number | null;
  maxElevationMeters: number | null;
  totalAscentMeters: number;
  totalDescentMeters: number;
  maxGradePercent: number;
  peakPoint: ElevationPoint | null;
  points: ElevationPoint[];
  highAltitudeZones: AltitudeZone[];
  message: string | null;
}

export interface PlacePhotoResult {
  objectUrl: string;
  attributionText: string | null;
  attributionUri: string | null;
}
