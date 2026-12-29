import TerrainIcon from "@mui/icons-material/Terrain";
import TrendingDownIcon from "@mui/icons-material/TrendingDown";
import TrendingUpIcon from "@mui/icons-material/TrendingUp";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import { Box, Chip, Paper, Skeleton, Stack, Typography } from "@mui/material";
import { useMemo, useState } from "react";

import { useThemeMode } from "@/app/theme/ThemeContext";
import type { MapElevationCursor } from "@/shared/maps";

import type { ElevationPoint, TripElevationResponse } from "../types/routeIntelligence";
import { formatElevationValue } from "../utils/dailyRouteStats";

interface ElevationProfileChartProps {
  elevation?: TripElevationResponse;
  isLoading?: boolean;
  distanceUnit?: "Kilometers" | "Miles";
  onHoverPoint?: (cursor: MapElevationCursor | null) => void;
}

const SVG_WIDTH = 720;
const SVG_HEIGHT = 176;
const PAD = { top: 20, right: 20, bottom: 28, left: 52 };
const CHART_W = SVG_WIDTH - PAD.left - PAD.right;
const CHART_H = SVG_HEIGHT - PAD.top - PAD.bottom;

export default function ElevationProfileChart({
  elevation,
  isLoading = false,
  distanceUnit = "Kilometers",
  onHoverPoint,
}: ElevationProfileChartProps) {
  const { resolvedTheme } = useThemeMode();
  const isDark = resolvedTheme === "dark";
  const [hoverIdx, setHoverIdx] = useState<number | null>(null);

  const chartData = useMemo(() => {
    if (!elevation?.isAvailable || elevation.points.length < 2) {
      return null;
    }

    const pts = elevation.points;
    const minDist = pts[0].distanceFromStartKm;
    const maxDist = Math.max(minDist + 0.1, pts[pts.length - 1].distanceFromStartKm);
    const rawMin = elevation.minElevationMeters ?? Math.min(...pts.map((p) => p.elevationMeters));
    const rawMax = elevation.maxElevationMeters ?? Math.max(...pts.map((p) => p.elevationMeters));
    const rangePad = Math.max(80, (rawMax - rawMin) * 0.15);
    const yMin = Math.max(0, Math.floor((rawMin - rangePad) / 50) * 50);
    const yMax = Math.ceil((rawMax + rangePad) / 50) * 50;

    const toX = (distKm: number) => PAD.left + ((distKm - minDist) / (maxDist - minDist)) * CHART_W;
    const toY = (meters: number) =>
      PAD.top + CHART_H - ((meters - yMin) / Math.max(1, yMax - yMin)) * CHART_H;

    const linePath = pts
      .map((p, idx) => `${idx === 0 ? "M" : "L"}${toX(p.distanceFromStartKm).toFixed(1)},${toY(p.elevationMeters).toFixed(1)}`)
      .join(" ");

    const areaPath =
      `${linePath} L${toX(pts[pts.length - 1].distanceFromStartKm).toFixed(1)},${(PAD.top + CHART_H).toFixed(1)} ` +
      `L${toX(pts[0].distanceFromStartKm).toFixed(1)},${(PAD.top + CHART_H).toFixed(1)} Z`;

    const yTicks = [yMin, yMin + (yMax - yMin) / 2, yMax];
    const xTicks = [minDist, minDist + (maxDist - minDist) / 2, maxDist];

    const y3000 = yMax > 3000 ? toY(Math.max(yMin, 3000)) : null;
    const y4000 = yMax > 4000 ? toY(Math.max(yMin, 4000)) : null;

    return {
      pts,
      minDist,
      maxDist,
      yMin,
      yMax,
      toX,
      toY,
      linePath,
      areaPath,
      yTicks,
      xTicks,
      y3000,
      y4000,
    };
  }, [elevation]);

  if (isLoading) {
    return (
      <Paper sx={{ p: 2, borderRadius: 2.5, border: "1px solid", borderColor: "divider" }}>
        <Skeleton variant="text" width={180} height={24} />
        <Skeleton variant="rounded" width="100%" height={150} sx={{ mt: 1 }} />
      </Paper>
    );
  }

  if (!chartData || !elevation) {
    return null;
  }

  const handlePointerMove = (event: React.PointerEvent<SVGSVGElement>) => {
    const rect = event.currentTarget.getBoundingClientRect();
    if (rect.width <= 0) return;

    const svgX = ((event.clientX - rect.left) / rect.width) * SVG_WIDTH;
    const ratio = Math.max(0, Math.min(1, (svgX - PAD.left) / CHART_W));
    const targetDist = chartData.minDist + ratio * (chartData.maxDist - chartData.minDist);

    let closest = 0;
    let bestDelta = Infinity;
    for (let i = 0; i < chartData.pts.length; i++) {
      const delta = Math.abs(chartData.pts[i].distanceFromStartKm - targetDist);
      if (delta < bestDelta) {
        bestDelta = delta;
        closest = i;
      }
    }

    setHoverIdx(closest);
    const pt = chartData.pts[closest];
    onHoverPoint?.({
      latitude: pt.latitude,
      longitude: pt.longitude,
      elevationMeters: pt.elevationMeters,
      distanceFromStartKm: pt.distanceFromStartKm,
    });
  };

  const handlePointerLeave = () => {
    setHoverIdx(null);
    onHoverPoint?.(null);
  };

  const hoveredPoint: ElevationPoint | null =
    hoverIdx !== null ? chartData.pts[hoverIdx] ?? null : null;

  const hasAmsCaution = elevation.highAltitudeZones.length > 0;
  const hasExtremeAms = elevation.highAltitudeZones.some((z) => z.severity === "Extreme");
  const peak = elevation.peakPoint;

  const strokeColor = isDark ? "#bef264" : "#4f46e5";
  const gridColor = isDark ? "rgba(148,163,184,0.16)" : "rgba(15,23,42,0.1)";
  const labelColor = isDark ? "#94a3b8" : "#475569";

  const formatDist = (km: number) =>
    distanceUnit === "Miles" ? `${(km * 0.621371).toFixed(0)} mi` : `${Math.round(km)} km`;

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
        direction={{ xs: "column", sm: "row" }}
        spacing={1}
        sx={{ alignItems: { xs: "flex-start", sm: "center" }, justifyContent: "space-between", mb: 1 }}
      >
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
          <TerrainIcon sx={{ fontSize: 18, color: strokeColor }} />
          <Typography variant="subtitle2" sx={{ fontWeight: 800, fontFamily: '"Outfit", sans-serif' }}>
            Elevation Profile
          </Typography>
          {hasAmsCaution && (
            <Chip
              size="small"
              icon={<WarningAmberIcon sx={{ fontSize: 13 }} />}
              label={hasExtremeAms ? "Extreme Altitude >4,000m" : "AMS Zone >3,000m"}
              sx={{
                height: 20,
                fontSize: "0.62rem",
                fontWeight: 800,
                bgcolor: hasExtremeAms ? "rgba(239,68,68,0.16)" : "rgba(245,158,11,0.16)",
                color: hasExtremeAms ? "#ef4444" : "#f59e0b",
              }}
            />
          )}
        </Stack>

        <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
          <Stack direction="row" spacing={0.35} sx={{ alignItems: "center" }}>
            <TrendingUpIcon sx={{ fontSize: 14, color: "#10b981" }} />
            <Typography className="font-mono" sx={{ fontSize: "0.68rem", fontWeight: 700 }}>
              +{formatElevationValue(elevation.totalAscentMeters, distanceUnit)}
            </Typography>
          </Stack>
          <Stack direction="row" spacing={0.35} sx={{ alignItems: "center" }}>
            <TrendingDownIcon sx={{ fontSize: 14, color: "#f97316" }} />
            <Typography className="font-mono" sx={{ fontSize: "0.68rem", fontWeight: 700 }}>
              -{formatElevationValue(elevation.totalDescentMeters, distanceUnit)}
            </Typography>
          </Stack>
          {peak && (
            <Typography className="font-mono" sx={{ fontSize: "0.68rem", fontWeight: 700, color: "text.secondary" }}>
              Peak {formatElevationValue(peak.elevationMeters, distanceUnit)}
            </Typography>
          )}
          <Typography className="font-mono" sx={{ fontSize: "0.68rem", fontWeight: 700, color: "text.secondary" }}>
            Max {Math.abs(elevation.maxGradePercent).toFixed(1)}%
          </Typography>
        </Stack>
      </Stack>

      <Box sx={{ width: "100%", touchAction: "pan-y" }}>
        <svg
          viewBox={`0 0 ${SVG_WIDTH} ${SVG_HEIGHT}`}
          role="img"
          aria-label="Route elevation profile chart"
          style={{ width: "100%", height: "auto", display: "block", cursor: "crosshair" }}
          onPointerMove={handlePointerMove}
          onPointerLeave={handlePointerLeave}
        >
          <defs>
            <linearGradient id="rpElevationFill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor={strokeColor} stopOpacity={isDark ? 0.35 : 0.25} />
              <stop offset="100%" stopColor={strokeColor} stopOpacity={0.02} />
            </linearGradient>
          </defs>

          {/* AMS caution bands (>3,000m amber, >4,000m crimson) */}
          {chartData.y3000 !== null && (
            <rect
              x={PAD.left}
              y={chartData.y4000 ?? PAD.top}
              width={CHART_W}
              height={Math.max(0, chartData.y3000 - (chartData.y4000 ?? PAD.top))}
              fill="rgba(245, 158, 11, 0.1)"
            />
          )}
          {chartData.y4000 !== null && (
            <rect
              x={PAD.left}
              y={PAD.top}
              width={CHART_W}
              height={Math.max(0, chartData.y4000 - PAD.top)}
              fill="rgba(239, 68, 68, 0.12)"
            />
          )}

          {/* Horizontal gridlines + Y labels */}
          {chartData.yTicks.map((tick) => {
            const y = chartData.toY(tick);
            return (
              <g key={tick}>
                <line x1={PAD.left} x2={PAD.left + CHART_W} y1={y} y2={y} stroke={gridColor} strokeDasharray="3 4" />
                <text
                  x={PAD.left - 8}
                  y={y + 4}
                  textAnchor="end"
                  fill={labelColor}
                  fontSize="10"
                  fontFamily="JetBrains Mono, monospace"
                >
                  {formatElevationValue(tick, distanceUnit)}
                </text>
              </g>
            );
          })}

          {/* X axis labels */}
          {chartData.xTicks.map((tick, idx) => (
            <text
              key={`${tick}-${idx}`}
              x={chartData.toX(tick)}
              y={SVG_HEIGHT - 8}
              textAnchor={idx === 0 ? "start" : idx === 2 ? "end" : "middle"}
              fill={labelColor}
              fontSize="10"
              fontFamily="JetBrains Mono, monospace"
            >
              {formatDist(tick)}
            </text>
          ))}

          {/* Area & Line */}
          <path d={chartData.areaPath} fill="url(#rpElevationFill)" />
          <path d={chartData.linePath} fill="none" stroke={strokeColor} strokeWidth="2.5" strokeLinejoin="round" />

          {/* Stop ticks */}
          {chartData.pts
            .filter((p) => Boolean(p.stopId))
            .map((p, idx) => {
              const x = chartData.toX(p.distanceFromStartKm);
              const y = chartData.toY(p.elevationMeters);
              return (
                <circle
                  key={`${p.stopId}-${idx}`}
                  cx={x}
                  cy={y}
                  r="3.2"
                  fill={isDark ? "#0f172a" : "#ffffff"}
                  stroke={strokeColor}
                  strokeWidth="2"
                />
              );
            })}

          {/* Peak callout dot */}
          {peak && (
            <circle
              cx={chartData.toX(peak.distanceFromStartKm)}
              cy={chartData.toY(peak.elevationMeters)}
              r="4.5"
              fill={hasExtremeAms ? "#ef4444" : "#f59e0b"}
              stroke="#ffffff"
              strokeWidth="1.5"
            />
          )}

          {/* Hover crosshair */}
          {hoveredPoint && (
            <g>
              <line
                x1={chartData.toX(hoveredPoint.distanceFromStartKm)}
                x2={chartData.toX(hoveredPoint.distanceFromStartKm)}
                y1={PAD.top}
                y2={PAD.top + CHART_H}
                stroke={strokeColor}
                strokeOpacity="0.65"
                strokeDasharray="4 3"
              />
              <circle
                cx={chartData.toX(hoveredPoint.distanceFromStartKm)}
                cy={chartData.toY(hoveredPoint.elevationMeters)}
                r="5.5"
                fill={strokeColor}
                stroke="#0f172a"
                strokeWidth="2"
              />
            </g>
          )}
        </svg>
      </Box>

      {hoveredPoint && (
        <Stack direction="row" spacing={1.5} sx={{ mt: 0.75, alignItems: "center", justifyContent: "space-between" }}>
          <Typography className="font-mono" sx={{ fontSize: "0.7rem", fontWeight: 700, color: strokeColor }}>
            {hoveredPoint.label ? `${hoveredPoint.label} · ` : ""}
            {formatElevationValue(hoveredPoint.elevationMeters, distanceUnit)} at{" "}
            {formatDist(hoveredPoint.distanceFromStartKm)}
          </Typography>
          {hoveredPoint.gradePercent !== null && (
            <Typography className="font-mono" sx={{ fontSize: "0.68rem", color: "text.secondary" }}>
              Grade {hoveredPoint.gradePercent > 0 ? "+" : ""}
              {hoveredPoint.gradePercent.toFixed(1)}%
            </Typography>
          )}
        </Stack>
      )}
    </Paper>
  );
}
