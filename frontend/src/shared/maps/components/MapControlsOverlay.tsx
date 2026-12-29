import LayersIcon from "@mui/icons-material/Layers";
import MapIcon from "@mui/icons-material/Map";
import TerrainIcon from "@mui/icons-material/Terrain";
import { Box, Chip, Stack, Tooltip } from "@mui/material";

import { useThemeMode } from "@/app/theme/ThemeContext";

import type { DayRouteSummary, MapLayerType } from "../types/map";
import {
  formatShortDistance,
  formatShortDuration,
  getDayColor,
} from "../utils/mapRouteUtils";

interface MapControlsOverlayProps {
  mapTypeId: MapLayerType;
  onMapTypeChange: (layer: MapLayerType) => void;
  daySummaries: DayRouteSummary[];
  dayFilter: number | null;
  onDayFilterChange: (day: number | null) => void;
  distanceUnit?: "Kilometers" | "Miles";
}

const LAYER_OPTIONS: Array<{ value: MapLayerType; label: string; icon: React.ReactNode }> = [
  { value: "roadmap", label: "Map", icon: <MapIcon sx={{ fontSize: 14 }} /> },
  { value: "terrain", label: "Terrain", icon: <TerrainIcon sx={{ fontSize: 14 }} /> },
  { value: "hybrid", label: "Satellite", icon: <LayersIcon sx={{ fontSize: 14 }} /> },
];

export default function MapControlsOverlay({
  mapTypeId,
  onMapTypeChange,
  daySummaries,
  dayFilter,
  onDayFilterChange,
  distanceUnit = "Kilometers",
}: MapControlsOverlayProps) {
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const surfaceBg = isDark ? "rgba(18, 20, 22, 0.85)" : "rgba(255, 255, 255, 0.92)";
  const surfaceBorder = isDark ? "rgba(255, 255, 255, 0.14)" : "rgba(15, 23, 42, 0.12)";
  const activeText = "#ffffff";
  const idleText = isDark ? "#e2e8f0" : "#1e293b";

  return (
    <>
      {/* Map / Terrain / Satellite Toggle (Top-Left) */}
      <Stack
        direction="row"
        spacing={0.5}
        sx={{
          position: "absolute",
          top: 12,
          left: 12,
          zIndex: 10,
          p: 0.4,
          borderRadius: 2,
          bgcolor: surfaceBg,
          border: "1px solid",
          borderColor: surfaceBorder,
          backdropFilter: "blur(10px)",
          boxShadow: isDark ? "0 4px 14px rgba(0,0,0,0.55)" : "0 4px 14px rgba(15,23,42,0.12)",
        }}
      >
        {LAYER_OPTIONS.map((opt) => {
          const active = mapTypeId === opt.value;
          return (
            <Tooltip key={opt.value} title={`${opt.label} view`}>
              <Chip
                size="small"
                icon={opt.icon as React.ReactElement}
                label={opt.label}
                onClick={() => onMapTypeChange(opt.value)}
                sx={{
                  height: 26,
                  fontSize: "0.7rem",
                  fontWeight: 700,
                  borderRadius: 1.5,
                  bgcolor: active ? "primary.main" : "transparent",
                  color: active ? activeText : idleText,
                  "& .MuiChip-icon": {
                    color: active ? activeText : isDark ? "#94a3b8" : "#64748b",
                  },
                  "&:hover": {
                    bgcolor: active
                      ? "primary.dark"
                      : isDark
                        ? "rgba(255,255,255,0.08)"
                        : "rgba(15,23,42,0.06)",
                  },
                }}
              />
            </Tooltip>
          );
        })}
      </Stack>

      {/* Day Filter Chips + Saddle-Time Pills (Bottom-Left) */}
      {daySummaries.length > 1 && (
        <Box
          sx={{
            position: "absolute",
            bottom: 12,
            left: 12,
            right: 12,
            zIndex: 9,
            display: "flex",
            gap: 0.75,
            overflowX: "auto",
            pb: 0.5,
            pointerEvents: "none",
            "&::-webkit-scrollbar": { height: 4 },
            "&::-webkit-scrollbar-thumb": {
              bgcolor: "rgba(148,163,184,0.35)",
              borderRadius: 2,
            },
          }}
        >
          <Chip
            size="small"
            label="All Days"
            onClick={() => onDayFilterChange(null)}
            sx={{
              pointerEvents: "auto",
              flexShrink: 0,
              height: 28,
              fontSize: "0.7rem",
              fontWeight: 700,
              backdropFilter: "blur(10px)",
              bgcolor: dayFilter === null ? "primary.main" : surfaceBg,
              color: dayFilter === null ? "#ffffff" : idleText,
              border: "1px solid",
              borderColor: dayFilter === null ? "primary.main" : surfaceBorder,
              boxShadow: isDark ? "0 4px 12px rgba(0,0,0,0.45)" : "0 4px 12px rgba(15,23,42,0.1)",
            }}
          />

          {daySummaries.map((summary) => {
            const active = dayFilter === summary.dayNumber;
            const dayColor = getDayColor(summary.dayNumber);
            const distText = formatShortDistance(summary.distanceMeters, distanceUnit);
            const durText = formatShortDuration(summary.durationMillis);
            const parts = [`Day ${summary.dayNumber}`];
            if (distText) parts.push(distText);
            if (durText) parts.push(durText);

            return (
              <Chip
                key={summary.dayNumber}
                size="small"
                onClick={() => onDayFilterChange(active ? null : summary.dayNumber)}
                icon={
                  <Box
                    sx={{
                      width: 8,
                      height: 8,
                      borderRadius: "50%",
                      bgcolor: active ? "#ffffff" : dayColor,
                      ml: "8px !important",
                    }}
                  />
                }
                label={parts.join(" · ")}
                sx={{
                  pointerEvents: "auto",
                  flexShrink: 0,
                  height: 28,
                  fontSize: "0.7rem",
                  fontWeight: 700,
                  fontFamily: '"JetBrains Mono", monospace',
                  backdropFilter: "blur(10px)",
                  bgcolor: active ? dayColor : surfaceBg,
                  color: active ? "#ffffff" : idleText,
                  border: "1px solid",
                  borderColor: active ? dayColor : surfaceBorder,
                  boxShadow: isDark ? "0 4px 12px rgba(0,0,0,0.45)" : "0 4px 12px rgba(15,23,42,0.1)",
                  "&:hover": {
                    bgcolor: active ? dayColor : isDark ? "rgba(30,41,59,0.95)" : "rgba(241,245,249,0.98)",
                  },
                }}
              />
            );
          })}
        </Box>
      )}
    </>
  );
}
