export function formatTimeFromIso(iso: string | null): string | null {
  if (!iso) return null;
  const match = iso.match(/T(\d{2}:\d{2})/);
  return match ? match[1] : null;
}

export function formatDaylightWindow(
  sunriseIso: string | null,
  sunsetIso: string | null,
  daylightMinutes: number | null
): string | null {
  const sunrise = formatTimeFromIso(sunriseIso);
  const sunset = formatTimeFromIso(sunsetIso);
  if (!sunrise || !sunset) return null;

  if (daylightMinutes !== null && daylightMinutes > 0) {
    const h = Math.floor(daylightMinutes / 60);
    const m = daylightMinutes % 60;
    return `${sunrise} – ${sunset} (${h}h ${m}m)`;
  }

  return `${sunrise} – ${sunset}`;
}

/**
 * Flags days where planned driving time consumes >= 75% of available daylight.
 */
export function isTightAgainstSunset(
  dayDriveDurationMillis: number,
  daylightMinutes: number | null
): boolean {
  if (!daylightMinutes || daylightMinutes <= 0 || dayDriveDurationMillis <= 0) {
    return false;
  }

  const driveMinutes = dayDriveDurationMillis / 60000;
  return driveMinutes / daylightMinutes >= 0.75;
}

export function formatElevationValue(
  meters: number,
  unit: "Kilometers" | "Miles" = "Kilometers"
): string {
  if (unit === "Miles") {
    return `${Math.round(meters * 3.28084).toLocaleString()} ft`;
  }
  return `${Math.round(meters).toLocaleString()} m`;
}
