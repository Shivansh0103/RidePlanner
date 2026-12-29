import CloseIcon from "@mui/icons-material/Close";
import RouteIcon from "@mui/icons-material/Route";
import TerrainIcon from "@mui/icons-material/Terrain";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import WbSunnyIcon from "@mui/icons-material/WbSunny";
import {
  Box,
  Button,
  Chip,
  IconButton,
  Paper,
  Stack,
  Typography,
} from "@mui/material";

import { useThemeMode } from "@/app/theme/ThemeContext";

import type { MapStop, MapStopWeatherHint } from "../types/map";
import type { RouteLeg } from "../types/route";
import {
  formatShortDistance,
  formatShortDuration,
  getDayColor,
  getStopCategoryStyle,
} from "../utils/mapRouteUtils";

interface StopInfoPopoverProps {
  stop: MapStop;
  stopIndex: number;
  incomingLeg?: RouteLeg;
  weather?: MapStopWeatherHint;
  elevationMeters?: number | null;
  distanceUnit?: "Kilometers" | "Miles";
  photoSlot?: React.ReactNode;
  onClose: () => void;
  onViewInTimeline?: (stopId: string) => void;
}

export default function StopInfoPopover({
  stop,
  stopIndex,
  incomingLeg,
  weather,
  elevationMeters,
  distanceUnit = "Kilometers",
  photoSlot,
  onClose,
  onViewInTimeline,
}: StopInfoPopoverProps) {
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  const categoryStyle = getStopCategoryStyle(stop.category);
  const dayColor = getDayColor(stop.dayNumber ?? 1);

  const elevationText =
    elevationMeters !== null && elevationMeters !== undefined
      ? distanceUnit === "Miles"
        ? `${Math.round(elevationMeters * 3.28084).toLocaleString()} ft`
        : `${Math.round(elevationMeters).toLocaleString()} m`
      : null;

  const legDist = incomingLeg ? formatShortDistance(incomingLeg.distanceMeters, distanceUnit) : "";
  const legDur = incomingLeg ? formatShortDuration(incomingLeg.durationMillis) : "";

  return (
    <Paper
      elevation={8}
      sx={{
        position: "absolute",
        right: 12,
        bottom: { xs: 52, sm: 50 },
        zIndex: 12,
        width: { xs: "calc(100% - 24px)", sm: 290 },
        maxWidth: 320,
        borderRadius: 2.5,
        overflow: "hidden",
        bgcolor: isDark ? "rgba(18, 20, 22, 0.94)" : "rgba(255, 255, 255, 0.97)",
        border: "1px solid",
        borderColor: isDark ? "rgba(255,255,255,0.14)" : "rgba(15,23,42,0.12)",
        backdropFilter: "blur(14px)",
      }}
    >
      {photoSlot && (
        <Box sx={{ position: "relative", height: 112, width: "100%", overflow: "hidden" }}>
          {photoSlot}
          <IconButton
            size="small"
            aria-label="Close stop details"
            onClick={onClose}
            sx={{
              position: "absolute",
              top: 6,
              right: 6,
              bgcolor: "rgba(15,23,42,0.65)",
              color: "#ffffff",
              "&:hover": { bgcolor: "rgba(15,23,42,0.88)" },
            }}
          >
            <CloseIcon sx={{ fontSize: 16 }} />
          </IconButton>
        </Box>
      )}

      <Box sx={{ p: 1.5 }}>
        <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", justifyContent: "space-between", mb: 0.75 }}>
          <Stack direction="row" spacing={0.6} sx={{ alignItems: "center", flexWrap: "wrap" }}>
            <Chip
              size="small"
              label={`#${stopIndex + 1} · ${categoryStyle.label}`}
              sx={{
                height: 20,
                fontSize: "0.64rem",
                fontWeight: 800,
                bgcolor: `${categoryStyle.color}22`,
                color: isDark ? "#e2e8f0" : "#0f172a",
                border: `1px solid ${categoryStyle.color}55`,
              }}
            />
            {stop.dayNumber && (
              <Chip
                size="small"
                label={`Day ${stop.dayNumber}`}
                sx={{
                  height: 20,
                  fontSize: "0.64rem",
                  fontWeight: 700,
                  bgcolor: `${dayColor}22`,
                  color: dayColor,
                  border: `1px solid ${dayColor}55`,
                }}
              />
            )}
          </Stack>

          {!photoSlot && (
            <IconButton size="small" aria-label="Close stop details" onClick={onClose}>
              <CloseIcon sx={{ fontSize: 16 }} />
            </IconButton>
          )}
        </Stack>

        <Typography variant="subtitle2" sx={{ fontWeight: 800, lineHeight: 1.25 }}>
          {stop.name ?? "Unnamed stop"}
        </Typography>

        {stop.formattedAddress && (
          <Typography
            variant="caption"
            color="text.secondary"
            sx={{
              display: "-webkit-box",
              WebkitLineClamp: 2,
              WebkitBoxOrient: "vertical",
              overflow: "hidden",
              mt: 0.35,
            }}
          >
            {stop.formattedAddress}
          </Typography>
        )}

        {(weather || elevationText || legDist) && (
          <Stack direction="row" spacing={0.6} sx={{ mt: 1.1, flexWrap: "wrap", gap: 0.5 }}>
            {weather && (weather.tempMinC !== null || weather.tempMaxC !== null) && (
              <Chip
                size="small"
                icon={weather.hasHazard ? <WarningAmberIcon sx={{ fontSize: 13 }} /> : <WbSunnyIcon sx={{ fontSize: 13 }} />}
                label={`${weather.tempMinC !== null ? Math.round(weather.tempMinC) : "—"}° / ${weather.tempMaxC !== null ? Math.round(weather.tempMaxC) : "—"}°`}
                sx={{
                  height: 22,
                  fontSize: "0.66rem",
                  fontWeight: 700,
                  bgcolor: weather.hasHazard ? "rgba(245,158,11,0.18)" : "rgba(56,189,248,0.14)",
                  color: weather.hasHazard ? "#f59e0b" : isDark ? "#7dd3fc" : "#0284c7",
                }}
              />
            )}
            {elevationText && (
              <Chip
                size="small"
                icon={<TerrainIcon sx={{ fontSize: 13 }} />}
                label={elevationText}
                sx={{
                  height: 22,
                  fontSize: "0.66rem",
                  fontWeight: 700,
                  fontFamily: '"JetBrains Mono", monospace',
                }}
              />
            )}
            {legDist && (
              <Chip
                size="small"
                icon={<RouteIcon sx={{ fontSize: 13 }} />}
                label={`+${legDist}${legDur ? ` · ${legDur}` : ""}`}
                sx={{
                  height: 22,
                  fontSize: "0.66rem",
                  fontWeight: 700,
                  fontFamily: '"JetBrains Mono", monospace',
                }}
              />
            )}
          </Stack>
        )}

        {onViewInTimeline && (
          <Button
            size="small"
            fullWidth
            variant="outlined"
            onClick={() => onViewInTimeline(stop.id)}
            sx={{ mt: 1.2, py: 0.35, fontSize: "0.7rem", fontWeight: 700 }}
          >
            View in Timeline
          </Button>
        )}
      </Box>
    </Paper>
  );
}
