import { AdvancedMarker } from "@vis.gl/react-google-maps";

import StopMarker from "./components/StopMarker";
import type { MapStop } from "./types/map";

interface StopMarkerLayerProps {
  stops: MapStop[];
  selectedStopId?: string | null;
  dayFilter?: number | null;
  onStopSelect?: (stopId: string) => void;
}

export default function StopMarkerLayer({
  stops,
  selectedStopId,
  dayFilter = null,
  onStopSelect,
}: StopMarkerLayerProps) {
  return (
    <>
      {stops.map((stop, index) => {
        const stopDay = stop.dayNumber ?? 1;
        const dimmed = dayFilter !== null && stopDay !== dayFilter;

        return (
          <AdvancedMarker
            key={stop.id}
            position={{
              lat: stop.latitude!,
              lng: stop.longitude!,
            }}
            zIndex={selectedStopId === stop.id ? 200 : dimmed ? 1 : 50 + index}
            onClick={() => onStopSelect?.(stop.id)}
          >
            <StopMarker
              number={index + 1}
              category={stop.category}
              isFirst={index === 0 && stops.length > 1}
              isLast={index === stops.length - 1 && stops.length > 1}
              selected={selectedStopId === stop.id}
              dimmed={dimmed}
            />
          </AdvancedMarker>
        );
      })}
    </>
  );
}
