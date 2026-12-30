import { Box, Button, Stack } from "@mui/material";
import { useMemo, useState } from "react";

import type { MapStopWeatherHint } from "@/shared/maps/types/map";
import type { RouteLeg } from "@/shared/maps/types/route";

import { useScrollToSelection } from "../hooks/useScrollToSelection";
import type { TripStop } from "../types/tripStop";
import { groupStopsByDay } from "../utils/groupStopsByDay";
import { TimelineDay } from "./TimelineDay";

type TripStopsTimelineViewProps = {
  stops: TripStop[];
  onEdit: (stop: TripStop) => void;
  onDelete: (stop: TripStop) => void;
  routeLegs?: RouteLeg[];

  selectedStopId?: string | null;
  onStopSelect?: (stopId: string) => void;

  weatherByStopId?: Record<string, MapStopWeatherHint>;
  elevationByStopId?: Record<string, number>;
  distanceUnit?: "Kilometers" | "Miles";
  expandedOverrides?: Record<number, boolean>;
  onExpandedOverridesChange?: React.Dispatch<React.SetStateAction<Record<number, boolean>>>;
};

export function TripStopsTimelineView({
  stops,
  onEdit,
  onDelete,
  routeLegs,
  selectedStopId,
  onStopSelect,
  weatherByStopId,
  elevationByStopId,
  distanceUnit = "Kilometers",
  expandedOverrides: controlledOverrides,
  onExpandedOverridesChange,
}: TripStopsTimelineViewProps) {
  const groups = useMemo(() => groupStopsByDay(stops, routeLegs), [stops, routeLegs]);
  const { registerRef } = useScrollToSelection(selectedStopId);

  // Default first 2 days open so long multi-day trips stay calm and scannable.
  const [internalOverrides, setInternalOverrides] = useState<Record<number, boolean>>({});
  const expandedOverrides = controlledOverrides ?? internalOverrides;
  const setExpandedOverrides = onExpandedOverridesChange ?? setInternalOverrides;

  const isDayExpanded = (dayNumber: number, index: number) =>
    expandedOverrides[dayNumber] ?? index < 2;

  const allExpanded = groups.every((g, idx) => isDayExpanded(g.dayNumber, idx));

  const toggleDay = (dayNumber: number, index: number) => {
    setExpandedOverrides((prev) => ({
      ...prev,
      [dayNumber]: !isDayExpanded(dayNumber, index),
    }));
  };

  const setAllExpanded = (value: boolean) => {
    const next: Record<number, boolean> = {};
    for (const group of groups) {
      next[group.dayNumber] = value;
    }
    setExpandedOverrides(next);
  };

  return (
    <Box role="region" aria-label="Trip stops timeline" sx={{ py: { xs: 0.5, sm: 1 } }}>
      {groups.length > 2 && (
        <Stack direction="row" sx={{ justifyContent: "flex-end", mb: 1.5 }}>
          <Button
            size="small"
            variant="text"
            onClick={() => setAllExpanded(!allExpanded)}
            sx={{ textTransform: "none", fontWeight: 600, fontSize: "0.75rem", py: 0.25 }}
          >
            {allExpanded ? "Collapse all days" : "Expand all days"}
          </Button>
        </Stack>
      )}

      <Stack spacing={{ xs: 2.5, sm: 3.5 }}>
        {groups.map((group, idx) => (
          <TimelineDay
            key={group.date.toISOString()}
            group={group}
            onEdit={onEdit}
            onDelete={onDelete}
            routeLegs={routeLegs}
            selectedStopId={selectedStopId}
            onStopSelect={onStopSelect}
            registerRef={registerRef}
            weatherByStopId={weatherByStopId}
            elevationByStopId={elevationByStopId}
            distanceUnit={distanceUnit}
            expanded={isDayExpanded(group.dayNumber, idx)}
            onToggleExpanded={() => toggleDay(group.dayNumber, idx)}
          />
        ))}
      </Stack>
    </Box>
  );
}
