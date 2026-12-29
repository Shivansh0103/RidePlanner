import { Polyline } from "@vis.gl/react-google-maps";
import { useMemo } from "react";

import { useThemeMode } from "@/app/theme/ThemeContext";

import { useRoute } from "./hooks/useRoute";
import type { MapStop } from "./types/map";
import {
  detectOverlappingSegments,
  getDayColor,
  sliceRouteByLegs,
} from "./utils/mapRouteUtils";

interface RouteLayerProps {
  stops: MapStop[];
  dayFilter?: number | null;
  selectedStopId?: string | null;
}

export default function RouteLayer({
  stops,
  dayFilter = null,
  selectedStopId = null,
}: RouteLayerProps) {
  const { route } = useRoute(stops);
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const hasDistinctDays = useMemo(() => {
    const days = new Set(stops.map((s) => s.dayNumber ?? 1));
    return days.size > 1;
  }, [stops]);

  const segments = useMemo(() => {
    if (!route?.geometry?.path?.length) return [];
    return sliceRouteByLegs(route.geometry.path, stops);
  }, [route, stops]);

  const overlapFlags = useMemo(
    () => (hasDistinctDays ? detectOverlappingSegments(segments) : segments.map(() => false)),
    [segments, hasDistinctDays]
  );

  if (!route) {
    return null;
  }

  // Single polyline fallback if legs couldn't be sliced cleanly or only 1 day exists with no filter
  if (segments.length === 0 || (!hasDistinctDays && dayFilter === null && !selectedStopId)) {
    const path = route.geometry.path
      .filter((point) => point.latitude !== null && point.longitude !== null)
      .map((point) => ({
        lat: point.latitude!,
        lng: point.longitude!,
      }));

    if (path.length === 0) {
      return null;
    }

    return (
      <Polyline
        path={path}
        strokeColor={isDark ? "#818cf8" : "#4f46e5"}
        strokeOpacity={0.92}
        strokeWeight={6}
        zIndex={2}
      />
    );
  }

  return (
    <>
      {segments.map((seg, idx) => {
        const isDayActive = dayFilter === null || seg.dayNumber === dayFilter;
        const isFocusedDay = dayFilter !== null && seg.dayNumber === dayFilter;
        const isConnectedToSelected =
          Boolean(selectedStopId) &&
          (seg.startStopId === selectedStopId || seg.endStopId === selectedStopId);
        const useDashedOverlap =
          hasDistinctDays && dayFilter === null && Boolean(overlapFlags[idx]);

        const color = hasDistinctDays
          ? getDayColor(seg.dayNumber)
          : isDark
            ? "#818cf8"
            : "#4f46e5";

        const zIndex = isFocusedDay
          ? 10
          : isConnectedToSelected
            ? 8
            : useDashedOverlap
              ? 6
              : isDayActive
                ? 3
                : 1;

        if (useDashedOverlap) {
          const dashIcons: google.maps.IconSequence[] = [
            {
              icon: {
                path: "M 0,-1 0,1",
                strokeColor: color,
                strokeOpacity: 0.95,
                strokeWeight: isConnectedToSelected ? 4 : 3,
                scale: 4.5,
              },
              offset: "0",
              repeat: "28px",
            },
          ];

          return (
            <Polyline
              key={`${seg.startStopId}-${seg.endStopId}-${idx}-dash`}
              path={seg.path}
              strokeOpacity={0}
              icons={dashIcons}
              zIndex={zIndex}
            />
          );
        }

        return (
          <Polyline
            key={`${seg.startStopId}-${seg.endStopId}-${idx}`}
            path={seg.path}
            strokeColor={color}
            strokeOpacity={!isDayActive ? 0.18 : isFocusedDay || isConnectedToSelected ? 1 : 0.9}
            strokeWeight={!isDayActive ? 3.5 : isFocusedDay ? 6 : isConnectedToSelected ? 6.5 : 5}
            zIndex={zIndex}
          />
        );
      })}
    </>
  );
}
