export type WeatherBucket =
  | "clear"
  | "cloudy"
  | "rain"
  | "snow"
  | "storm"
  | "unknown";

export interface WeatherTheme {
  bucket: WeatherBucket;
  accentDark: string;
  accentLight: string;
  cardWashDark: string;
  cardWashLight: string;
  borderDark: string;
  borderLight: string;
  chipBgDark: string;
  chipBgLight: string;
  chipBorderDark: string;
  chipBorderLight: string;
}

const WEATHER_THEMES: Record<WeatherBucket, WeatherTheme> = {
  clear: {
    bucket: "clear",
    accentDark: "#fbbf24",
    accentLight: "#b45309",
    cardWashDark: "rgba(251, 191, 36, 0.19)",
    cardWashLight: "rgba(251, 191, 36, 0.21)",
    borderDark: "rgba(251, 191, 36, 0.42)",
    borderLight: "rgba(217, 119, 6, 0.4)",
    chipBgDark: "rgba(251, 191, 36, 0.2)",
    chipBgLight: "rgba(251, 191, 36, 0.22)",
    chipBorderDark: "rgba(251, 191, 36, 0.48)",
    chipBorderLight: "rgba(217, 119, 6, 0.46)",
  },
  cloudy: {
    bucket: "cloudy",
    accentDark: "#cbd5e1",
    accentLight: "#475569",
    cardWashDark: "rgba(148, 163, 184, 0.2)",
    cardWashLight: "rgba(100, 116, 139, 0.17)",
    borderDark: "rgba(148, 163, 184, 0.42)",
    borderLight: "rgba(100, 116, 139, 0.38)",
    chipBgDark: "rgba(148, 163, 184, 0.22)",
    chipBgLight: "rgba(100, 116, 139, 0.18)",
    chipBorderDark: "rgba(148, 163, 184, 0.48)",
    chipBorderLight: "rgba(100, 116, 139, 0.44)",
  },
  rain: {
    bucket: "rain",
    accentDark: "#60a5fa",
    accentLight: "#1d4ed8",
    cardWashDark: "rgba(59, 130, 246, 0.22)",
    cardWashLight: "rgba(59, 130, 246, 0.17)",
    borderDark: "rgba(96, 165, 250, 0.44)",
    borderLight: "rgba(37, 99, 235, 0.38)",
    chipBgDark: "rgba(59, 130, 246, 0.23)",
    chipBgLight: "rgba(59, 130, 246, 0.19)",
    chipBorderDark: "rgba(96, 165, 250, 0.5)",
    chipBorderLight: "rgba(37, 99, 235, 0.44)",
  },
  snow: {
    bucket: "snow",
    accentDark: "#38bdf8",
    accentLight: "#0369a1",
    cardWashDark: "rgba(56, 189, 248, 0.22)",
    cardWashLight: "rgba(14, 165, 233, 0.18)",
    borderDark: "rgba(56, 189, 248, 0.45)",
    borderLight: "rgba(2, 132, 199, 0.4)",
    chipBgDark: "rgba(56, 189, 248, 0.23)",
    chipBgLight: "rgba(14, 165, 233, 0.2)",
    chipBorderDark: "rgba(56, 189, 248, 0.5)",
    chipBorderLight: "rgba(2, 132, 199, 0.46)",
  },
  storm: {
    bucket: "storm",
    accentDark: "#c084fc",
    accentLight: "#7e22ce",
    cardWashDark: "rgba(168, 85, 247, 0.22)",
    cardWashLight: "rgba(147, 51, 234, 0.17)",
    borderDark: "rgba(192, 132, 252, 0.45)",
    borderLight: "rgba(126, 34, 206, 0.38)",
    chipBgDark: "rgba(168, 85, 247, 0.23)",
    chipBgLight: "rgba(147, 51, 234, 0.19)",
    chipBorderDark: "rgba(192, 132, 252, 0.5)",
    chipBorderLight: "rgba(126, 34, 206, 0.44)",
  },
  unknown: {
    bucket: "unknown",
    accentDark: "#fbbf24",
    accentLight: "#b45309",
    cardWashDark: "rgba(20, 19, 19, 0.75)",
    cardWashLight: "#f8fafc",
    borderDark: "rgba(148, 163, 184, 0.2)",
    borderLight: "rgba(148, 163, 184, 0.28)",
    chipBgDark: "rgba(251, 191, 36, 0.12)",
    chipBgLight: "rgba(251, 191, 36, 0.15)",
    chipBorderDark: "rgba(251, 191, 36, 0.3)",
    chipBorderLight: "rgba(217, 119, 6, 0.3)",
  },
};

export function getWeatherBucket(code: number | null | undefined): WeatherBucket {
  if (code === null || code === undefined) return "unknown";
  if (code === 0 || code === 1) return "clear";
  if (code >= 95) return "storm";
  if ((code >= 71 && code <= 77) || code === 85 || code === 86) return "snow";
  if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)) return "rain";
  return "cloudy";
}

export function getWeatherTheme(code: number | null | undefined): WeatherTheme {
  return WEATHER_THEMES[getWeatherBucket(code)];
}
