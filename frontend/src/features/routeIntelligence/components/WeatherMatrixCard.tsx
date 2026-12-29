import AcUnitIcon from "@mui/icons-material/AcUnit";
import AirIcon from "@mui/icons-material/Air";
import CloudIcon from "@mui/icons-material/Cloud";
import GrainIcon from "@mui/icons-material/Grain";
import ThunderstormIcon from "@mui/icons-material/Thunderstorm";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import WaterDropIcon from "@mui/icons-material/WaterDrop";
import WbSunnyIcon from "@mui/icons-material/WbSunny";
import WbTwilightIcon from "@mui/icons-material/WbTwilight";
import { Box, Chip, Paper, Skeleton, Stack, Typography } from "@mui/material";

import { useThemeMode } from "@/app/theme/ThemeContext";
import {
  type DayRouteSummary,
  formatShortDistance,
  formatShortDuration,
  getDayColor,
} from "@/shared/maps";

import type {
  TripWeatherResponse,
  WeatherDataSource,
  WeatherHazardCode,
} from "../types/routeIntelligence";
import {
  formatDaylightWindow,
  isTightAgainstSunset,
} from "../utils/dailyRouteStats";

interface WeatherMatrixCardProps {
  weather?: TripWeatherResponse;
  isLoading?: boolean;
  dayByStopId: Record<string, number>;
  daySummaries?: DayRouteSummary[];
  dayFilter?: number | null;
  distanceUnit?: "Kilometers" | "Miles";
  selectedStopId?: string | null;
  onStopSelect?: (stopId: string) => void;
}

function WeatherGlyph({ code }: { code: number | null }) {
  const sx = { fontSize: 20 };
  if (code === null) return <CloudIcon sx={{ ...sx, color: "text.secondary" }} />;
  if (code === 0 || code === 1) return <WbSunnyIcon sx={{ ...sx, color: "#fbbf24" }} />;
  if (code >= 95) return <ThunderstormIcon sx={{ ...sx, color: "#a855f7" }} />;
  if ((code >= 71 && code <= 77) || code === 85 || code === 86) {
    return <AcUnitIcon sx={{ ...sx, color: "#38bdf8" }} />;
  }
  if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)) {
    return <GrainIcon sx={{ ...sx, color: "#60a5fa" }} />;
  }
  return <CloudIcon sx={{ ...sx, color: "#94a3b8" }} />;
}

function hazardMeta(code: WeatherHazardCode): { label: string; color: string } {
  switch (code) {
    case "Freezing":
      return { label: "Freezing", color: "#38bdf8" };
    case "HeavyRain":
      return { label: "Heavy Rain", color: "#3b82f6" };
    case "HighWind":
      return { label: "High Wind", color: "#f59e0b" };
    case "SnowOrFog":
      return { label: "Snow / Fog", color: "#a78bfa" };
  }
}

function sourceBadge(source: WeatherDataSource): { label: string; color: string } | null {
  switch (source) {
    case "Forecast":
      return { label: "Forecast", color: "#10b981" };
    case "TypicalConditions":
      return { label: "Typical Conditions", color: "#f59e0b" };
    case "Historical":
      return { label: "Historical", color: "#94a3b8" };
    default:
      return null;
  }
}

export default function WeatherMatrixCard({
  weather,
  isLoading = false,
  dayByStopId,
  daySummaries = [],
  dayFilter = null,
  distanceUnit = "Kilometers",
  selectedStopId = null,
  onStopSelect,
}: WeatherMatrixCardProps) {
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";

  if (isLoading) {
    return (
      <Paper
        sx={{
          p: 2,
          borderRadius: 2.5,
          border: "1px solid",
          borderColor: "divider",
          bgcolor: "background.paper",
        }}
      >
        <Typography variant="subtitle2" sx={{ fontWeight: 800, mb: 1.5 }}>
          Route Weather Matrix
        </Typography>
        <Stack direction="row" spacing={1.5} sx={{ overflowX: "auto" }}>
          {[1, 2, 3].map((k) => (
            <Skeleton key={k} variant="rounded" width={210} height={140} sx={{ flexShrink: 0 }} />
          ))}
        </Stack>
      </Paper>
    );
  }

  if (!weather || (!weather.isAvailable && weather.items.length === 0)) {
    return null;
  }

  const visibleItems = weather.items.filter((item) => {
    if (dayFilter === null) return true;
    const itemDay = dayByStopId[item.stopId] ?? 1;
    return itemDay === dayFilter;
  });

  if (visibleItems.length === 0) {
    return null;
  }

  const primarySource = visibleItems.find((i) => i.source !== "Unavailable")?.source;
  const topBadge = primarySource ? sourceBadge(primarySource) : null;
  const summaryByDay = new Map(daySummaries.map((s) => [s.dayNumber, s]));

  return (
    <Paper
      className="glass-panel neo-convex"
      sx={{
        p: 2,
        borderRadius: 2.5,
        border: "1px solid",
        borderColor: "divider",
        bgcolor: "background.paper",
      }}
    >
      <Stack
        direction="row"
        spacing={1}
        sx={{ alignItems: "center", justifyContent: "space-between", mb: 1.5, flexWrap: "wrap", rowGap: 0.75 }}
      >
        <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
          <WbSunnyIcon sx={{ fontSize: 18, color: "#38bdf8" }} />
          <Typography variant="subtitle2" sx={{ fontWeight: 800, fontFamily: '"Outfit", sans-serif' }}>
            Route Weather Matrix
          </Typography>
          {topBadge && (
            <Chip
              size="small"
              label={topBadge.label}
              sx={{
                height: 20,
                fontSize: "0.62rem",
                fontWeight: 800,
                bgcolor: `${topBadge.color}22`,
                color: topBadge.color,
                border: `1px solid ${topBadge.color}44`,
              }}
            />
          )}
        </Stack>
        {primarySource === "TypicalConditions" && (
          <Typography variant="caption" color="text.secondary">
            Historical same-week reference (&gt;16 days out)
          </Typography>
        )}
      </Stack>

      <Stack
        direction="row"
        spacing={1.5}
        sx={{
          overflowX: "auto",
          pb: 0.75,
          "&::-webkit-scrollbar": { height: 6 },
          "&::-webkit-scrollbar-thumb": {
            bgcolor: "rgba(148,163,184,0.35)",
            borderRadius: 3,
          },
        }}
      >
        {visibleItems.map((item) => {
          const dayNum = dayByStopId[item.stopId] ?? 1;
          const dayColor = getDayColor(dayNum);
          const daySummary = summaryByDay.get(dayNum);
          const daylight = formatDaylightWindow(item.sunrise, item.sunset, item.daylightMinutes);
          const tightSunset = daySummary
            ? isTightAgainstSunset(daySummary.durationMillis, item.daylightMinutes)
            : false;
          const isSelected = selectedStopId === item.stopId;
          const saddleDist = daySummary ? formatShortDistance(daySummary.distanceMeters, distanceUnit) : "";
          const saddleDur = daySummary ? formatShortDuration(daySummary.durationMillis) : "";

          return (
            <Box
              key={`${item.stopId}-${item.date}`}
              onClick={() => onStopSelect?.(item.stopId)}
              sx={{
                minWidth: 215,
                maxWidth: 240,
                flexShrink: 0,
                p: 1.5,
                borderRadius: 2,
                cursor: onStopSelect ? "pointer" : "default",
                bgcolor: isDark ? "rgba(20, 19, 19, 0.75)" : "#f8fafc",
                border: "1px solid",
                borderColor: isSelected ? dayColor : "divider",
                borderTop: `3px solid ${dayColor}`,
                transition: "all 0.15s ease",
                "&:hover": onStopSelect ? { borderColor: dayColor, transform: "translateY(-1px)" } : undefined,
              }}
            >
              <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 0.75 }}>
                <Typography
                  className="font-mono"
                  sx={{ fontSize: "0.62rem", fontWeight: 800, color: dayColor, textTransform: "uppercase" }}
                >
                  Day {dayNum} · {item.date.slice(5)}
                </Typography>
                <WeatherGlyph code={item.weatherCode} />
              </Stack>

              <Typography
                variant="body2"
                sx={{
                  fontWeight: 800,
                  whiteSpace: "nowrap",
                  overflow: "hidden",
                  textOverflow: "ellipsis",
                }}
              >
                {item.stopName}
              </Typography>

              {item.source === "Unavailable" ? (
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.75 }}>
                  {item.message ?? "Weather unavailable"}
                </Typography>
              ) : (
                <>
                  <Stack direction="row" spacing={1} sx={{ alignItems: "baseline", mt: 0.6 }}>
                    <Typography className="font-mono" sx={{ fontSize: "1.05rem", fontWeight: 800 }}>
                      {item.tempMinC !== null ? Math.round(item.tempMinC) : "—"}°
                      <Box component="span" sx={{ color: "text.secondary", fontWeight: 500 }}>
                        {" / "}
                      </Box>
                      {item.tempMaxC !== null ? Math.round(item.tempMaxC) : "—"}°C
                    </Typography>
                    {item.conditionLabel && (
                      <Typography variant="caption" color="text.secondary" noWrap>
                        {item.conditionLabel}
                      </Typography>
                    )}
                  </Stack>

                  <Stack direction="row" spacing={1.25} sx={{ mt: 0.75, color: "text.secondary" }}>
                    <Stack direction="row" spacing={0.35} sx={{ alignItems: "center" }}>
                      <WaterDropIcon sx={{ fontSize: 13, color: "#60a5fa" }} />
                      <Typography className="font-mono" sx={{ fontSize: "0.66rem", fontWeight: 700 }}>
                        {item.precipitationProbabilityPct !== null
                          ? `${item.precipitationProbabilityPct}%`
                          : item.precipitationMm !== null
                            ? `${item.precipitationMm.toFixed(1)} mm`
                            : "—"}
                      </Typography>
                    </Stack>

                    <Stack direction="row" spacing={0.35} sx={{ alignItems: "center" }}>
                      <AirIcon sx={{ fontSize: 13 }} />
                      <Typography className="font-mono" sx={{ fontSize: "0.66rem", fontWeight: 700 }}>
                        {item.maxWindSpeedKmh !== null ? `${Math.round(item.maxWindSpeedKmh)} km/h` : "—"}
                      </Typography>
                    </Stack>
                  </Stack>

                  {(saddleDist || saddleDur) && (
                    <Typography
                      className="font-mono"
                      sx={{ fontSize: "0.62rem", color: "text.secondary", mt: 0.6 }}
                    >
                      {[saddleDist, saddleDur].filter(Boolean).join(" · ")}
                    </Typography>
                  )}

                  {daylight && (
                    <Stack direction="row" spacing={0.4} sx={{ alignItems: "center", mt: 0.5 }}>
                      <WbTwilightIcon
                        sx={{ fontSize: 13, color: tightSunset ? "#f59e0b" : "text.secondary" }}
                      />
                      <Typography
                        className="font-mono"
                        sx={{
                          fontSize: "0.6rem",
                          color: tightSunset ? "#f59e0b" : "text.secondary",
                          fontWeight: tightSunset ? 700 : 500,
                        }}
                      >
                        {daylight}
                      </Typography>
                    </Stack>
                  )}

                  {tightSunset && (
                    <Chip
                      size="small"
                      icon={<WarningAmberIcon sx={{ fontSize: 12 }} />}
                      label="Tight vs. sunset"
                      sx={{
                        mt: 0.65,
                        height: 18,
                        fontSize: "0.58rem",
                        fontWeight: 700,
                        bgcolor: "rgba(245,158,11,0.16)",
                        color: "#f59e0b",
                      }}
                    />
                  )}

                  {item.hazards.length > 0 && (
                    <Stack direction="row" spacing={0.4} sx={{ mt: 0.7, flexWrap: "wrap", gap: 0.4 }}>
                      {item.hazards.map((h) => {
                        const meta = hazardMeta(h);
                        return (
                          <Chip
                            key={h}
                            size="small"
                            label={meta.label}
                            sx={{
                              height: 18,
                              fontSize: "0.58rem",
                              fontWeight: 800,
                              bgcolor: `${meta.color}22`,
                              color: meta.color,
                              border: `1px solid ${meta.color}44`,
                            }}
                          />
                        );
                      })}
                    </Stack>
                  )}
                </>
              )}
            </Box>
          );
        })}
      </Stack>
    </Paper>
  );
}
