import AcUnitIcon from "@mui/icons-material/AcUnit";
import CloudIcon from "@mui/icons-material/Cloud";
import GrainIcon from "@mui/icons-material/Grain";
import ThunderstormIcon from "@mui/icons-material/Thunderstorm";
import WbSunnyIcon from "@mui/icons-material/WbSunny";
import type { SxProps, Theme } from "@mui/material";

import { getWeatherTheme } from "../utils/weatherTheme";

interface WeatherGlyphProps {
  code: number | null | undefined;
  fontSize?: number;
  sx?: SxProps<Theme>;
}

export default function WeatherGlyph({ code, fontSize = 20, sx }: WeatherGlyphProps) {
  const weatherTheme = getWeatherTheme(code);
  const iconSx: SxProps<Theme> = [
    {
      fontSize,
      color: (theme) =>
        weatherTheme.bucket === "unknown"
          ? theme.palette.text.secondary
          : theme.palette.mode === "dark"
            ? weatherTheme.accentDark
            : weatherTheme.accentLight,
    },
    ...(Array.isArray(sx) ? sx : sx ? [sx] : []),
  ];

  switch (weatherTheme.bucket) {
    case "clear":
      return <WbSunnyIcon sx={iconSx} />;
    case "storm":
      return <ThunderstormIcon sx={iconSx} />;
    case "snow":
      return <AcUnitIcon sx={iconSx} />;
    case "rain":
      return <GrainIcon sx={iconSx} />;
    case "cloudy":
    case "unknown":
    default:
      return <CloudIcon sx={iconSx} />;
  }
}
