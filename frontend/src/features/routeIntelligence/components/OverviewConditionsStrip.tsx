import AirIcon from "@mui/icons-material/Air";
import TerrainIcon from "@mui/icons-material/Terrain";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import WbSunnyIcon from "@mui/icons-material/WbSunny";
import { Box, Chip, Paper, Skeleton, Stack, Typography } from "@mui/material";

import type {
  TripElevationResponse,
  TripWeatherResponse,
} from "../types/routeIntelligence";
import { formatElevationValue } from "../utils/dailyRouteStats";

interface OverviewConditionsStripProps {
  weather?: TripWeatherResponse;
  elevation?: TripElevationResponse;
  isLoadingWeather?: boolean;
  isLoadingElevation?: boolean;
  distanceUnit?: "Kilometers" | "Miles";
  onOpenItinerary?: () => void;
}

export default function OverviewConditionsStrip({
  weather,
  elevation,
  isLoadingWeather = false,
  isLoadingElevation = false,
  distanceUnit = "Kilometers",
  onOpenItinerary,
}: OverviewConditionsStripProps) {
  const isLoading = isLoadingWeather || isLoadingElevation;

  const availableDays = weather?.items.filter((i) => i.source !== "Unavailable") ?? [];
  const tempMin = availableDays.reduce<number | null>(
    (acc, d) => (d.tempMinC !== null ? (acc === null ? d.tempMinC : Math.min(acc, d.tempMinC)) : acc),
    null
  );
  const tempMax = availableDays.reduce<number | null>(
    (acc, d) => (d.tempMaxC !== null ? (acc === null ? d.tempMaxC : Math.max(acc, d.tempMaxC)) : acc),
    null
  );
  const maxWind = availableDays.reduce<number | null>(
    (acc, d) =>
      d.maxWindSpeedKmh !== null
        ? acc === null
          ? d.maxWindSpeedKmh
          : Math.max(acc, d.maxWindSpeedKmh)
        : acc,
    null
  );
  const hazardCount = availableDays.reduce((sum, d) => sum + d.hazards.length, 0);
  const sourceLabel = availableDays.some((d) => d.source === "Forecast")
    ? "Live Forecast"
    : availableDays.some((d) => d.source === "TypicalConditions")
      ? "Typical Conditions"
      : availableDays.length > 0
        ? "Historical"
        : null;

  const peakMeters = elevation?.isAvailable ? elevation.maxElevationMeters : null;
  const hasAmsRisk = peakMeters !== null && peakMeters >= 3000;

  if (!isLoading && availableDays.length === 0 && peakMeters === null) {
    return null;
  }

  return (
    <Paper
      onClick={onOpenItinerary}
      className="glass-panel neo-convex"
      sx={{
        p: { xs: 1.5, sm: 2 },
        borderRadius: 2.5,
        border: "1px solid",
        borderColor: "divider",
        bgcolor: "background.paper",
        cursor: onOpenItinerary ? "pointer" : "default",
        transition: "border-color 0.2s ease",
        "&:hover": onOpenItinerary ? { borderColor: "primary.main" } : undefined,
      }}
    >
      {isLoading ? (
        <Stack direction="row" spacing={2}>
          <Skeleton variant="rounded" width={140} height={38} />
          <Skeleton variant="rounded" width={140} height={38} />
          <Skeleton variant="rounded" width={120} height={38} />
        </Stack>
      ) : (
        <Stack
          direction={{ xs: "column", sm: "row" }}
          spacing={{ xs: 1.5, sm: 2.5 }}
          sx={{ alignItems: { xs: "flex-start", sm: "center" }, justifyContent: "space-between", flexWrap: "wrap" }}
        >
          <Stack direction="row" spacing={2.5} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 1 }}>
            {(tempMin !== null || tempMax !== null) && (
              <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                <WbSunnyIcon sx={{ color: "#38bdf8", fontSize: 20 }} />
                <Box>
                  <Typography className="font-mono" sx={{ fontSize: "0.58rem", color: "text.secondary", fontWeight: 700, textTransform: "uppercase", letterSpacing: "0.06em" }}>
                    {sourceLabel ?? "Weather"}
                  </Typography>
                  <Typography className="font-mono" sx={{ fontSize: "0.9rem", fontWeight: 800 }}>
                    {tempMin !== null ? Math.round(tempMin) : "—"}° – {tempMax !== null ? Math.round(tempMax) : "—"}°C
                  </Typography>
                </Box>
              </Stack>
            )}

            {maxWind !== null && (
              <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                <AirIcon sx={{ color: "text.secondary", fontSize: 19 }} />
                <Box>
                  <Typography className="font-mono" sx={{ fontSize: "0.58rem", color: "text.secondary", fontWeight: 700, textTransform: "uppercase", letterSpacing: "0.06em" }}>
                    Peak Wind
                  </Typography>
                  <Typography className="font-mono" sx={{ fontSize: "0.9rem", fontWeight: 800 }}>
                    {Math.round(maxWind)} km/h
                  </Typography>
                </Box>
              </Stack>
            )}

            {peakMeters !== null && (
              <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                <TerrainIcon sx={{ color: hasAmsRisk ? "#f59e0b" : "#10b981", fontSize: 20 }} />
                <Box>
                  <Typography className="font-mono" sx={{ fontSize: "0.58rem", color: "text.secondary", fontWeight: 700, textTransform: "uppercase", letterSpacing: "0.06em" }}>
                    Peak Altitude
                  </Typography>
                  <Typography className="font-mono" sx={{ fontSize: "0.9rem", fontWeight: 800 }}>
                    {formatElevationValue(peakMeters, distanceUnit)}
                    {elevation?.peakPoint?.label ? ` · ${elevation.peakPoint.label}` : ""}
                  </Typography>
                </Box>
              </Stack>
            )}
          </Stack>

          <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", flexWrap: "wrap" }}>
            {hasAmsRisk && (
              <Chip
                size="small"
                icon={<WarningAmberIcon sx={{ fontSize: 14 }} />}
                label={peakMeters! >= 4000 ? "Extreme AMS >4,000m" : "AMS Caution >3,000m"}
                sx={{
                  height: 24,
                  fontSize: "0.66rem",
                  fontWeight: 800,
                  bgcolor: peakMeters! >= 4000 ? "rgba(239,68,68,0.16)" : "rgba(245,158,11,0.16)",
                  color: peakMeters! >= 4000 ? "#ef4444" : "#f59e0b",
                  border: "1px solid",
                  borderColor: peakMeters! >= 4000 ? "rgba(239,68,68,0.35)" : "rgba(245,158,11,0.35)",
                }}
              />
            )}
            {hazardCount > 0 && (
              <Chip
                size="small"
                icon={<WarningAmberIcon sx={{ fontSize: 14 }} />}
                label={`${hazardCount} Weather Alert${hazardCount === 1 ? "" : "s"}`}
                sx={{
                  height: 24,
                  fontSize: "0.66rem",
                  fontWeight: 800,
                  bgcolor: "rgba(245,158,11,0.16)",
                  color: "#f59e0b",
                  border: "1px solid rgba(245,158,11,0.35)",
                }}
              />
            )}
          </Stack>
        </Stack>
      )}
    </Paper>
  );
}
