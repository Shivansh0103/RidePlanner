import AttractionsIcon from "@mui/icons-material/Attractions";
import CoffeeIcon from "@mui/icons-material/Coffee";
import FlagIcon from "@mui/icons-material/Flag";
import HotelIcon from "@mui/icons-material/Hotel";
import LocalGasStationIcon from "@mui/icons-material/LocalGasStation";
import LocationOnIcon from "@mui/icons-material/LocationOn";
import RestaurantIcon from "@mui/icons-material/Restaurant";
import SportsScoreIcon from "@mui/icons-material/SportsScore";
import { Box, Typography } from "@mui/material";

import { getStopCategoryStyle } from "../utils/mapRouteUtils";

interface StopMarkerProps {
  number: number;
  category?: number;
  isFirst?: boolean;
  isLast?: boolean;
  selected?: boolean;
  dimmed?: boolean;
}

function CategoryGlyph({
  category,
  isFirst,
  isLast,
}: {
  category?: number;
  isFirst?: boolean;
  isLast?: boolean;
}) {
  const iconSx = { fontSize: 16, color: "#ffffff" };
  if (isFirst) return <FlagIcon sx={iconSx} />;
  if (isLast) return <SportsScoreIcon sx={iconSx} />;

  switch (category) {
    case 1:
      return <HotelIcon sx={iconSx} />;
    case 2:
      return <LocalGasStationIcon sx={iconSx} />;
    case 3:
      return <RestaurantIcon sx={iconSx} />;
    case 4:
      return <CoffeeIcon sx={iconSx} />;
    case 5:
      return <AttractionsIcon sx={iconSx} />;
    case 6:
      return <FlagIcon sx={iconSx} />;
    default:
      return <LocationOnIcon sx={iconSx} />;
  }
}

export default function StopMarker({
  number,
  category,
  isFirst = false,
  isLast = false,
  selected = false,
  dimmed = false,
}: StopMarkerProps) {
  const style = getStopCategoryStyle(category);
  const bg = selected ? "#10b981" : isFirst ? "#22c55e" : isLast ? "#f97316" : style.color;
  const size = selected ? 42 : 34;

  return (
    <Box
      sx={{
        position: "relative",
        display: "flex",
        alignItems: "center",
        justifyContent: "center",
        width: size,
        height: size,
        bgcolor: bg,
        color: "#ffffff",
        borderRadius: "50%",
        border: selected ? "3px solid #ffffff" : "2.5px solid #ffffff",
        boxShadow: selected
          ? `0 0 0 6px ${bg}55, 0 8px 20px rgba(0,0,0,0.45)`
          : "0 4px 12px rgba(0,0,0,0.4)",
        opacity: dimmed ? 0.35 : 1,
        transform: selected ? "scale(1.08)" : "scale(1)",
        transition: "all 0.2s ease",
        cursor: "pointer",
        "&:hover": {
          transform: "scale(1.12)",
          opacity: 1,
        },
      }}
    >
      <CategoryGlyph category={category} isFirst={isFirst} isLast={isLast} />

      {/* Sequence badge */}
      <Box
        sx={{
          position: "absolute",
          top: -6,
          right: -6,
          minWidth: 18,
          height: 18,
          px: 0.4,
          borderRadius: "999px",
          bgcolor: "#0f172a",
          color: "#ffffff",
          border: "1.5px solid #ffffff",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          boxShadow: "0 2px 6px rgba(0,0,0,0.45)",
        }}
      >
        <Typography
          sx={{
            fontSize: "0.62rem",
            fontWeight: 800,
            lineHeight: 1,
            fontFamily: '"JetBrains Mono", monospace',
          }}
        >
          {number}
        </Typography>
      </Box>

      {/* Pin tail */}
      <Box
        sx={{
          position: "absolute",
          bottom: -7,
          width: 0,
          height: 0,
          borderLeft: "5px solid transparent",
          borderRight: "5px solid transparent",
          borderTop: `8px solid ${bg}`,
        }}
      />
    </Box>
  );
}
