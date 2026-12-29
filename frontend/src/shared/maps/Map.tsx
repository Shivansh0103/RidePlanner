import { Box } from "@mui/material";
import { Map as GoogleMap } from "@vis.gl/react-google-maps";
import { useMemo, useState } from "react";

import { useThemeMode } from "@/app/theme/ThemeContext";
import { ErrorBoundary } from "@/shared/components";

import ElevationCursorMarker from "./components/ElevationCursorMarker";
import MapControlsOverlay from "./components/MapControlsOverlay";
import { MapFallback } from "./components/MapFallback";
import StopInfoPopover from "./components/StopInfoPopover";
import { DEFAULT_MAP_CENTER, DEFAULT_MAP_ZOOM } from "./constants";
import { useRoute } from "./hooks/useRoute";
import MapCameraController from "./MapCameraController";
import RouteLayer from "./RouteLayer";
import StopMarkerLayer from "./StopMarkerLayer";
import type {
  MapElevationCursor,
  MapLayerType,
  MapStop,
  MapStopWeatherHint,
} from "./types/map";
import { computeDayRouteSummaries } from "./utils/mapRouteUtils";

export type { MapElevationCursor, MapLayerType, MapStop, MapStopWeatherHint };

export interface MapProps {
  center?: google.maps.LatLngLiteral;
  zoom?: number;
  style?: React.CSSProperties;
  stops?: MapStop[];
  selectedStopId?: string | null;
  onStopSelect?: (stopId: string) => void;
  showControls?: boolean;
  showStopPopover?: boolean;
  dayFilter?: number | null;
  onDayFilterChange?: (day: number | null) => void;
  weatherByStopId?: Record<string, MapStopWeatherHint>;
  elevationByStopId?: Record<string, number>;
  elevationCursor?: MapElevationCursor | null;
  distanceUnit?: "Kilometers" | "Miles";
  renderStopPhoto?: (stop: MapStop) => React.ReactNode;
  onViewStopInTimeline?: (stopId: string) => void;
}

const mapId = import.meta.env.VITE_GOOGLE_MAPS_MAP_ID;
const apiKey = import.meta.env.VITE_GOOGLE_MAPS_API_KEY;

// Tactical Obsidian dark mode map styles
const darkMapStyles: google.maps.MapTypeStyle[] = [
  { elementType: "geometry", stylers: [{ color: "#18181b" }] },
  { elementType: "labels.text.stroke", stylers: [{ color: "#18181b" }] },
  { elementType: "labels.text.fill", stylers: [{ color: "#9ca3af" }] },
  {
    featureType: "administrative.locality",
    elementType: "labels.text.fill",
    stylers: [{ color: "#e5e7eb" }],
  },
  {
    featureType: "poi",
    elementType: "labels.text.fill",
    stylers: [{ color: "#818cf8" }],
  },
  {
    featureType: "poi.park",
    elementType: "geometry",
    stylers: [{ color: "#1f2421" }],
  },
  {
    featureType: "road",
    elementType: "geometry",
    stylers: [{ color: "#27272a" }],
  },
  {
    featureType: "road",
    elementType: "geometry.stroke",
    stylers: [{ color: "#1c1c1f" }],
  },
  {
    featureType: "road.highway",
    elementType: "geometry",
    stylers: [{ color: "#3f3f46" }],
  },
  {
    featureType: "road.highway",
    elementType: "geometry.stroke",
    stylers: [{ color: "#27272a" }],
  },
  {
    featureType: "transit",
    elementType: "geometry",
    stylers: [{ color: "#232328" }],
  },
  {
    featureType: "water",
    elementType: "geometry",
    stylers: [{ color: "#09090b" }],
  },
  {
    featureType: "water",
    elementType: "labels.text.fill",
    stylers: [{ color: "#6b7280" }],
  },
];

export function Map({
  center = DEFAULT_MAP_CENTER,
  zoom = DEFAULT_MAP_ZOOM,
  style,
  stops = [],
  selectedStopId,
  onStopSelect,
  showControls = false,
  showStopPopover = false,
  dayFilter: controlledDayFilter,
  onDayFilterChange,
  weatherByStopId,
  elevationByStopId,
  elevationCursor,
  distanceUnit = "Kilometers",
  renderStopPhoto,
  onViewStopInTimeline,
}: MapProps) {
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const [mapTypeId, setMapTypeId] = useState<MapLayerType>("roadmap");
  const [internalDayFilter, setInternalDayFilter] = useState<number | null>(null);
  const [dismissedStopId, setDismissedStopId] = useState<string | null>(null);

  const dayFilter = controlledDayFilter !== undefined ? controlledDayFilter : internalDayFilter;
  const setDayFilter = (day: number | null) => {
    if (onDayFilterChange) {
      onDayFilterChange(day);
    } else {
      setInternalDayFilter(day);
    }
  };

  const validStops = useMemo(
    () =>
      stops.filter(
        (stop) =>
          stop.latitude !== null &&
          stop.longitude !== null &&
          (stop.latitude !== 0 || stop.longitude !== 0)
      ),
    [stops]
  );

  const { route } = useRoute(validStops);

  const daySummaries = useMemo(
    () => computeDayRouteSummaries(validStops, route?.legs ?? []),
    [validStops, route?.legs]
  );

  const handleStopSelect = (stopId: string) => {
    setDismissedStopId(null);
    onStopSelect?.(stopId);
  };

  const popoverStopIndex = useMemo(() => {
    if (!showStopPopover || !selectedStopId || selectedStopId === dismissedStopId) {
      return -1;
    }
    return validStops.findIndex((s) => s.id === selectedStopId);
  }, [showStopPopover, selectedStopId, dismissedStopId, validStops]);

  const popoverStop = popoverStopIndex >= 0 ? validStops[popoverStopIndex] : null;
  const incomingLeg = popoverStop
    ? route?.legs?.find((l) => l.endStopId === popoverStop.id)
    : undefined;

  // If no API key configured, gracefully degrade to text-based waypoint overview
  if (!apiKey) {
    return (
      <MapFallback
        stops={validStops}
        message="Google Maps API key is not configured."
      />
    );
  }

  return (
    <ErrorBoundary fallback={<MapFallback stops={validStops} />}>
      <Box sx={{ position: "relative", width: "100%", height: "100%" }}>
        <GoogleMap
          mapId={mapId}
          mapTypeId={mapTypeId}
          defaultCenter={center}
          defaultZoom={zoom}
          gestureHandling="greedy"
          disableDefaultUI={showControls}
          zoomControl={!showControls}
          colorScheme={isDark ? "DARK" : "LIGHT"}
          styles={
            mapId || mapTypeId !== "roadmap"
              ? undefined
              : isDark
                ? darkMapStyles
                : undefined
          }
          style={{
            width: "100%",
            height: "100%",
            ...style,
          }}
        >
          <MapCameraController
            stops={validStops}
            selectedStopId={selectedStopId}
            dayFilter={dayFilter}
          />

          <RouteLayer
            stops={validStops}
            dayFilter={dayFilter}
            selectedStopId={selectedStopId}
          />

          <StopMarkerLayer
            stops={validStops}
            selectedStopId={selectedStopId}
            dayFilter={dayFilter}
            onStopSelect={handleStopSelect}
          />

          <ElevationCursorMarker cursor={elevationCursor} />
        </GoogleMap>

        {showControls && (
          <MapControlsOverlay
            mapTypeId={mapTypeId}
            onMapTypeChange={setMapTypeId}
            daySummaries={daySummaries}
            dayFilter={dayFilter}
            onDayFilterChange={setDayFilter}
            distanceUnit={distanceUnit}
          />
        )}

        {popoverStop && (
          <StopInfoPopover
            stop={popoverStop}
            stopIndex={popoverStopIndex}
            incomingLeg={incomingLeg}
            weather={weatherByStopId?.[popoverStop.id]}
            elevationMeters={elevationByStopId?.[popoverStop.id]}
            distanceUnit={distanceUnit}
            photoSlot={renderStopPhoto ? renderStopPhoto(popoverStop) : undefined}
            onClose={() => setDismissedStopId(popoverStop.id)}
            onViewInTimeline={onViewStopInTimeline}
          />
        )}
      </Box>
    </ErrorBoundary>
  );
}
