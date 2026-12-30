import CenterFocusStrongIcon from "@mui/icons-material/CenterFocusStrong";
import { Button, Tooltip } from "@mui/material";
import { useMap } from "@vis.gl/react-google-maps";
import { useEffect, useMemo } from "react";

import { useThemeMode } from "@/app/theme/ThemeContext";

import { useRoute } from "./hooks/useRoute";
import type { MapStop } from "./types/map";
import { sliceRouteByLegs } from "./utils/mapRouteUtils";

interface MapCameraControllerProps {
  stops: MapStop[];
  selectedStopId?: string | null;
  dayFilter?: number | null;
}

const SINGLE_STOP_MAX_ZOOM = 13;

export default function MapCameraController({
  stops,
  selectedStopId,
  dayFilter = null,
}: MapCameraControllerProps) {
  const map = useMap();
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const validStops = useMemo(
    () =>
      stops.filter(
        (s) =>
          typeof s.latitude === "number" &&
          typeof s.longitude === "number" &&
          !isNaN(s.latitude) &&
          !isNaN(s.longitude) &&
          (s.latitude !== 0 || s.longitude !== 0)
      ),
    [stops]
  );

  const { route } = useRoute(validStops);

  const segments = useMemo(() => {
    if (!route?.geometry?.path?.length) return [];
    return sliceRouteByLegs(route.geometry.path, validStops);
  }, [route, validStops]);

  const stopsKey = validStops.map((s) => `${s.id}:${s.latitude},${s.longitude}`).join("|");
  const routeKey = `${segments.length}:${route?.geometry?.path?.length ?? 0}`;

  const fitBoundsSafe = (bounds: google.maps.LatLngBounds) => {
    if (!map || bounds.isEmpty()) return;

    map.fitBounds(bounds, 72);

    // Prevent Google Maps from zooming to rooftop level when only a single coordinate fits.
    google.maps.event.addListenerOnce(map, "idle", () => {
      const currentZoom = map.getZoom();
      if (typeof currentZoom === "number" && currentZoom > SINGLE_STOP_MAX_ZOOM) {
        map.setZoom(SINGLE_STOP_MAX_ZOOM);
      }
    });
  };

  const fitBoundsForStops = (targetStops: MapStop[]) => {
    if (!map || targetStops.length === 0) return;

    const bounds = new google.maps.LatLngBounds();
    targetStops.forEach((stop) => {
      bounds.extend({ lat: stop.latitude!, lng: stop.longitude! });
    });
    fitBoundsSafe(bounds);
  };

  const fitBoundsForDay = (day: number) => {
    if (!map) return;

    const bounds = new google.maps.LatLngBounds();
    const daySegments = segments.filter((seg) => seg.dayNumber === day);

    // Include every vertex of the day's driving path (including its departure stop from the prior day).
    for (const seg of daySegments) {
      for (const pt of seg.path) {
        bounds.extend(pt);
      }
      const startStop = validStops.find((s) => s.id === seg.startStopId);
      const endStop = validStops.find((s) => s.id === seg.endStopId);
      if (startStop) bounds.extend({ lat: startStop.latitude!, lng: startStop.longitude! });
      if (endStop) bounds.extend({ lat: endStop.latitude!, lng: endStop.longitude! });
    }

    // Include all stops assigned to that day (covers days with no inbound leg yet, e.g. Day 1).
    for (const stop of validStops) {
      if ((stop.dayNumber ?? 1) === day) {
        bounds.extend({ lat: stop.latitude!, lng: stop.longitude! });
      }
    }

    if (!bounds.isEmpty()) {
      fitBoundsSafe(bounds);
      return;
    }

    fitBoundsForStops(validStops);
  };

  // Fit bounds on route change or day filter toggle
  useEffect(() => {
    if (dayFilter !== null) {
      fitBoundsForDay(dayFilter);
      return;
    }
    fitBoundsForStops(validStops);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, stopsKey, routeKey, dayFilter]);

  // Pan gently to selected stop (only when it belongs to the active day filter)
  useEffect(() => {
    if (!map || !selectedStopId) return;
    const target = validStops.find((s) => s.id === selectedStopId);
    if (!target || !target.latitude || !target.longitude) return;
    if (dayFilter !== null && (target.dayNumber ?? 1) !== dayFilter) return;

    map.panTo({ lat: target.latitude, lng: target.longitude });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, selectedStopId]);

  if (validStops.length === 0) return null;

  return (
    <Tooltip title="Re-center Full Route Bounds">
      <Button
        size="small"
        onClick={() => fitBoundsForStops(validStops)}
        startIcon={<CenterFocusStrongIcon sx={{ fontSize: 15 }} />}
        sx={{
          position: "absolute",
          top: 12,
          right: 12,
          zIndex: 10,
          bgcolor: isDark ? "rgba(18, 20, 22, 0.85)" : "rgba(255, 255, 255, 0.92)",
          color: isDark ? "#a5b4fc" : "#4f46e5",
          borderColor: isDark ? "rgba(255, 255, 255, 0.14)" : "rgba(15, 23, 42, 0.14)",
          border: "1px solid",
          backdropFilter: "blur(10px)",
          fontFamily: '"JetBrains Mono", monospace',
          fontSize: "0.66rem",
          fontWeight: 800,
          letterSpacing: "0.04em",
          textTransform: "uppercase",
          px: 1.4,
          py: 0.55,
          boxShadow: isDark ? "0 4px 14px rgba(0, 0, 0, 0.6)" : "0 4px 14px rgba(15, 23, 42, 0.14)",
          "&:hover": {
            bgcolor: "#6366f1",
            color: "#ffffff",
            borderColor: "#6366f1",
            boxShadow: "0 0 16px rgba(99, 102, 241, 0.4)",
          },
        }}
      >
        Re-Center
      </Button>
    </Tooltip>
  );
}
