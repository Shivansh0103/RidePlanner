import { Box } from "@mui/material";
import { AdvancedMarker } from "@vis.gl/react-google-maps";

import type { MapElevationCursor } from "../types/map";

interface ElevationCursorMarkerProps {
  cursor: MapElevationCursor | null | undefined;
}

export default function ElevationCursorMarker({ cursor }: ElevationCursorMarkerProps) {
  if (!cursor) {
    return null;
  }

  return (
    <AdvancedMarker
      position={{ lat: cursor.latitude, lng: cursor.longitude }}
      zIndex={999}
    >
      <Box
        sx={{
          width: 18,
          height: 18,
          borderRadius: "50%",
          bgcolor: "#bef264",
          border: "3px solid #0f172a",
          boxShadow: "0 0 0 6px rgba(190, 242, 100, 0.35), 0 4px 12px rgba(0,0,0,0.5)",
          pointerEvents: "none",
        }}
      />
    </AdvancedMarker>
  );
}
