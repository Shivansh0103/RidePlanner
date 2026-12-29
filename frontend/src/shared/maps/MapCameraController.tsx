import CenterFocusStrongIcon from "@mui/icons-material/CenterFocusStrong";
import { Button, Tooltip } from "@mui/material";
import { useMap } from "@vis.gl/react-google-maps";
import { useEffect } from "react";

import { useThemeMode } from "@/app/theme/ThemeContext";

import type { MapStop } from "./types/map";

interface MapCameraControllerProps {
  stops: MapStop[];
  selectedStopId?: string | null;
  dayFilter?: number | null;
}

export default function MapCameraController({
  stops,
  selectedStopId,
  dayFilter = null,
}: MapCameraControllerProps) {
  const map = useMap();
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const validStops = stops.filter(
    (s) =>
      typeof s.latitude === "number" &&
      typeof s.longitude === "number" &&
      !isNaN(s.latitude) &&
      !isNaN(s.longitude) &&
      (s.latitude !== 0 || s.longitude !== 0)
  );

  const stopsKey = validStops.map((s) => `${s.id}:${s.latitude},${s.longitude}`).join("|");

  const fitBoundsForStops = (targetStops: MapStop[]) => {
    if (!map || targetStops.length === 0) {
      return;
    }

    const bounds = new google.maps.LatLngBounds();

    targetStops.forEach((stop) => {
      bounds.extend({
        lat: stop.latitude!,
        lng: stop.longitude!,
      });
    });

    if (!bounds.isEmpty()) {
      map.fitBounds(bounds, 80);
    }
  };

  // Fit bounds on route change or day filter toggle
  useEffect(() => {
    if (dayFilter !== null) {
      const dayStops = validStops.filter((s) => (s.dayNumber ?? 1) === dayFilter);
      if (dayStops.length > 0) {
        fitBoundsForStops(dayStops);
        return;
      }
    }
    fitBoundsForStops(validStops);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, stopsKey, dayFilter]);

  // Pan gently to selected stop
  useEffect(() => {
    if (!map || !selectedStopId) return;
    const target = validStops.find((s) => s.id === selectedStopId);
    if (target && target.latitude && target.longitude) {
      map.panTo({ lat: target.latitude, lng: target.longitude });
    }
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
