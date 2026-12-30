import CalendarTodayIcon from "@mui/icons-material/CalendarToday";
import DirectionsCarIcon from "@mui/icons-material/DirectionsCar";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import PlaceIcon from "@mui/icons-material/Place";
import WbTwilightIcon from "@mui/icons-material/WbTwilight";
import { Box, Chip, Collapse, IconButton, Paper, Stack, Typography } from "@mui/material";
import { useState } from "react";

import { formatDaylightWindow } from "@/features/routeIntelligence/utils/dailyRouteStats";
import type { MapStopWeatherHint } from "@/shared/maps/types/map";
import type { RouteLeg } from "@/shared/maps/types/route";
import { getDayColor } from "@/shared/maps/utils/mapRouteUtils";
import { formatDate } from "@/shared/utils/date";

import type { TimelineGroup } from "../types/timelineGroup";
import type { TripStop } from "../types/tripStop";
import { formatLegDistance, formatLegDuration } from "../utils/routeLegUtils";
import RouteLegConnector from "./RouteLegConnector";
import TripStopCard from "./TripStopCard";

type TimelineDayProps = {
  group: TimelineGroup;
  onEdit: (stop: TripStop) => void;
  onDelete: (stop: TripStop) => void;
  routeLegs?: RouteLeg[];

  selectedStopId?: string | null;
  onStopSelect?: (stopId: string) => void;

  registerRef?: (stopId: string) => (element: HTMLDivElement | null) => void;

  weatherByStopId?: Record<string, MapStopWeatherHint>;
  elevationByStopId?: Record<string, number>;
  distanceUnit?: "Kilometers" | "Miles";
  expanded?: boolean;
  onToggleExpanded?: () => void;
};

export function TimelineDay({
  group,
  onEdit,
  onDelete,
  routeLegs = [],
  selectedStopId,
  onStopSelect,
  registerRef,
  weatherByStopId,
  elevationByStopId,
  distanceUnit = "Kilometers",
  expanded,
  onToggleExpanded,
}: TimelineDayProps) {
  const [internalExpanded, setInternalExpanded] = useState(true);
  const isExpanded = expanded ?? internalExpanded;
  const toggleExpanded = onToggleExpanded ?? (() => setInternalExpanded((prev) => !prev));

  const dayColor = getDayColor(group.dayNumber);
  const firstDayWeather = group.stops
    .map((s) => weatherByStopId?.[s.id])
    .find((w) => w && w.sunrise && w.sunset);
  const daylightText = firstDayWeather
    ? formatDaylightWindow(
        firstDayWeather.sunrise ?? null,
        firstDayWeather.sunset ?? null,
        firstDayWeather.daylightMinutes ?? null
      )
    : null;
  const daylightRatio =
    firstDayWeather?.daylightMinutes &&
    firstDayWeather.daylightMinutes > 0 &&
    group.totalDurationMillis &&
    group.totalDurationMillis > 0
      ? Math.min(1, group.totalDurationMillis / 60000 / firstDayWeather.daylightMinutes)
      : null;

  const stopCountText = `${group.stopCount} ${group.stopCount === 1 ? "stop" : "stops"}`;

  const legMapByEndStop = new Map<string, RouteLeg>();
  for (const leg of routeLegs) {
    if (leg.endStopId) {
      legMapByEndStop.set(leg.endStopId, leg);
    }
  }

  const hasDayMetrics =
    group.totalDistanceMeters !== undefined && group.totalDurationMillis !== undefined;
  const dayDistanceText = hasDayMetrics ? formatLegDistance(group.totalDistanceMeters!) : "";
  const dayDurationText = hasDayMetrics ? formatLegDuration(group.totalDurationMillis!) : "";

  return (
    <Box
      component="section"
      aria-label={`Day ${group.dayNumber}: ${formatDate(group.date)}`}
      sx={{ position: "relative" }}
    >
      <Paper
        variant="outlined"
        onClick={toggleExpanded}
        sx={{
          position: "relative",
          overflow: "hidden",
          p: { xs: 1.5, sm: 2 },
          mb: { xs: 2, sm: 2.5 },
          borderRadius: 2,
          bgcolor: "action.hover",
          display: "flex",
          alignItems: "center",
          justifyContent: "space-between",
          flexWrap: "wrap",
          gap: 1.5,
          cursor: "pointer",
          transition: "background-color 0.2s ease-in-out, border-color 0.2s ease-in-out",
          "&:hover": {
            bgcolor: "action.selected",
          },
        }}
      >
        {daylightRatio !== null && (
          <Box
            title={`Planned driving uses ~${Math.round(daylightRatio * 100)}% of daylight`}
            sx={{
              position: "absolute",
              bottom: 0,
              left: 0,
              right: 0,
              height: 3,
              bgcolor: "divider",
            }}
          >
            <Box
              sx={{
                height: "100%",
                width: `${Math.round(daylightRatio * 100)}%`,
                bgcolor: daylightRatio >= 0.75 ? "#f59e0b" : "#10b981",
                transition: "width 0.3s ease",
              }}
            />
          </Box>
        )}
        <Stack
          direction="row"
          spacing={{ xs: 1, sm: 1.5 }}
          sx={{ alignItems: "center", flexWrap: "wrap" }}
        >
          <Box
            sx={{
              px: 1.5,
              py: 0.5,
              borderRadius: 1.5,
              bgcolor: dayColor,
              color: "#ffffff",
              fontWeight: 700,
              fontSize: "0.875rem",
              lineHeight: 1.2,
              letterSpacing: "0.02em",
            }}
          >
            Day {group.dayNumber}
          </Box>

          <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
            <CalendarTodayIcon fontSize="small" color="action" />
            <Typography
              component="h3"
              variant="subtitle1"
              sx={{
                fontWeight: 600,
                color: "text.primary",
                fontSize: { xs: "0.95rem", sm: "1rem" },
              }}
            >
              {formatDate(group.date)}
            </Typography>
          </Stack>
        </Stack>

        <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
          {daylightText && (
            <Chip
              icon={<WbTwilightIcon sx={{ fontSize: "0.85rem !important" }} />}
              label={daylightText}
              size="small"
              variant="outlined"
              sx={{
                fontWeight: 600,
                bgcolor: "background.paper",
                fontSize: "0.7rem",
                fontFamily: '"JetBrains Mono", monospace',
                borderColor: "divider",
              }}
            />
          )}

          {hasDayMetrics && (
            <Chip
              icon={<DirectionsCarIcon fontSize="small" />}
              label={`${dayDistanceText} • ${dayDurationText}`}
              size="small"
              color="primary"
              variant="outlined"
              sx={{
                fontWeight: 600,
                bgcolor: "background.paper",
                fontSize: "0.75rem",
              }}
            />
          )}

          <Chip
            icon={<PlaceIcon fontSize="small" />}
            label={stopCountText}
            size="small"
            variant="outlined"
            aria-label={`${stopCountText} scheduled for Day ${group.dayNumber}`}
            sx={{
              fontWeight: 500,
              bgcolor: "background.paper",
              borderColor: "divider",
            }}
          />

          <IconButton size="small" onClick={(e) => { e.stopPropagation(); toggleExpanded(); }}>
            {isExpanded ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
          </IconButton>
        </Stack>
      </Paper>

      <Collapse in={isExpanded} timeout="auto" unmountOnExit>
        <Box
          sx={{
            ml: { xs: 1, sm: 2.5 },
            pl: { xs: 1.5, sm: 3 },
            borderLeft: "2px dashed",
            borderColor: "divider",
            pb: 1,
          }}
        >
          <Stack spacing={0}>
            {group.stops.map((stop, index) => {
              const leg = legMapByEndStop.get(stop.id);

              return (
                <Box key={stop.id}>
                  {index > 0 && leg && (
                    <RouteLegConnector
                      distanceMeters={leg.distanceMeters}
                      durationMillis={leg.durationMillis}
                    />
                  )}

                  <TripStopCard
                    ref={registerRef?.(stop.id)}
                    stop={stop}
                    onEdit={onEdit}
                    onDelete={onDelete}
                    selected={stop.id === selectedStopId}
                    onStopSelect={onStopSelect}
                    weather={weatherByStopId?.[stop.id]}
                    elevationMeters={elevationByStopId?.[stop.id]}
                    distanceUnit={distanceUnit}
                  />
                </Box>
              );
            })}
          </Stack>
        </Box>
      </Collapse>
    </Box>
  );
}
