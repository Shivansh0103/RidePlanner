import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import { Box, Fade, Stack, Typography } from "@mui/material";
import { useState } from "react";

import type { TripStop } from "@/features/tripStops/types/tripStop";
import type { MapStopWeatherHint } from "@/shared/maps/types/map";
import type { RouteLeg } from "@/shared/maps/types/route";

import type { TripStopsViewMode } from "../types/tripStopsViewMode";
import TripStopsListView from "./TripStopsListView";
import { TripStopsTimelineView } from "./TripStopsTimelineView";
import ViewToggle from "./ViewToggle";

type TripStopsViewProps = {
  stops: TripStop[];
  onEdit: (stop: TripStop) => void;
  onDelete: (stop: TripStop) => void;
  onReorder?: (orderedStopIds: string[]) => void;
  headerAction?: React.ReactNode;
  routeLegs?: RouteLeg[];

  selectedStopId?: string | null;
  onStopSelect?: (stopId: string) => void;

  weatherByStopId?: Record<string, MapStopWeatherHint>;
  elevationByStopId?: Record<string, number>;
  distanceUnit?: "Kilometers" | "Miles";
  viewMode?: TripStopsViewMode;
  onViewModeChange?: (mode: TripStopsViewMode) => void;
  hideToggle?: boolean;
};

export default function TripStopsView({
  headerAction,
  routeLegs,
  weatherByStopId,
  elevationByStopId,
  distanceUnit = "Kilometers",
  viewMode: controlledViewMode,
  onViewModeChange,
  hideToggle = false,
  ...props
}: TripStopsViewProps) {
  const [internalViewMode, setInternalViewMode] = useState<TripStopsViewMode>("list");
  const viewMode = controlledViewMode ?? internalViewMode;
  const setViewMode = onViewModeChange ?? setInternalViewMode;
  // Lift day collapse state here so toggling List <-> Timeline preserves collapsed days.
  const [timelineExpandedOverrides, setTimelineExpandedOverrides] = useState<Record<number, boolean>>({});

  return (
    <>
      {(!hideToggle || headerAction || (viewMode === "list" && props.stops.length > 1)) && (
        <Box
          sx={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            gap: 1.5,
            mb: 1.2,
          }}
        >
          {!hideToggle && <ViewToggle value={viewMode} onChange={setViewMode} />}

          {viewMode === "list" && props.stops.length > 1 && (
            <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
              <DragIndicatorIcon sx={{ fontSize: 13, color: "#71717a" }} />
              <Typography
                className="font-mono"
                sx={{ fontSize: "0.66rem", color: "#71717a", fontWeight: 500 }}
              >
                Drag to reorder
              </Typography>
            </Stack>
          )}

          {headerAction}
        </Box>
      )}

      <Fade in key={viewMode} timeout={300}>
        <Box>
          {viewMode === "timeline" ? (
            <TripStopsTimelineView
              stops={props.stops}
              onEdit={props.onEdit}
              onDelete={props.onDelete}
              routeLegs={routeLegs}
              selectedStopId={props.selectedStopId}
              onStopSelect={props.onStopSelect}
              weatherByStopId={weatherByStopId}
              elevationByStopId={elevationByStopId}
              distanceUnit={distanceUnit}
              expandedOverrides={timelineExpandedOverrides}
              onExpandedOverridesChange={setTimelineExpandedOverrides}
            />
          ) : (
            <TripStopsListView
              stops={props.stops}
              onEdit={props.onEdit}
              onDelete={props.onDelete}
              onReorder={props.onReorder}
              routeLegs={routeLegs}
              selectedStopId={props.selectedStopId}
              onStopSelect={props.onStopSelect}
              weatherByStopId={weatherByStopId}
              elevationByStopId={elevationByStopId}
              distanceUnit={distanceUnit}
            />
          )}
        </Box>
      </Fade>
    </>
  );
}
