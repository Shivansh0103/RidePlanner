import AccountBalanceWalletIcon from "@mui/icons-material/AccountBalanceWallet";
import AltRouteIcon from "@mui/icons-material/AltRoute";
import AutoStoriesIcon from "@mui/icons-material/AutoStories";
import CalendarMonthIcon from "@mui/icons-material/CalendarMonth";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import ChecklistRtlIcon from "@mui/icons-material/ChecklistRtl";
import DashboardIcon from "@mui/icons-material/Dashboard";
import EditIcon from "@mui/icons-material/Edit";
import HotelIcon from "@mui/icons-material/Hotel";
import LocalGasStationIcon from "@mui/icons-material/LocalGasStation";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import ReceiptLongIcon from "@mui/icons-material/ReceiptLong";
import TwoWheelerIcon from "@mui/icons-material/TwoWheeler";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import {
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Grid,
  Paper,
  Stack,
  Tab,
  Tabs,
  Typography,
  useMediaQuery,
  useTheme,
} from "@mui/material";
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";

import { AccommodationsSection, useAccommodations } from "@/features/accommodations";
import { BudgetSection, useTripBudget } from "@/features/budget";
import { type ChecklistItem, useToggleChecklistItem, useTripChecklist } from "@/features/checklist";
import { useEmergencyContacts } from "@/features/contacts";
import { useProfile } from "@/features/profile";
import { useTripReadiness } from "@/features/readiness";
import {
  downsampleRoutePath,
  ElevationProfileChart,
  formatElevationValue,
  OverviewConditionsStrip,
  PlacePhotoBanner,
  PlacePhotoGalleryDialog,
  PlacePhotoThumbnail,
  selectCoverStopPlaceId,
  useTripElevation,
  useTripWeather,
  WeatherMatrixCard,
} from "@/features/routeIntelligence";
import { ItinerarySection, useCompleteTrip, useStartTrip, useTrip } from "@/features/trips";
import { useTripStops } from "@/features/tripStops";
import { BreadcrumbsBar } from "@/shared/components";
import {
  computeDayRouteSummaries,
  deriveDayNumber,
  Map as RouteMap,
  type MapElevationCursor,
  type MapStopWeatherHint,
  RouteSummary,
  useRoute,
} from "@/shared/maps";
import { ErrorState } from "@/shared/ui";
import { formatCurrency, formatDate } from "@/shared/utils";

import ActiveTripTodayBar from "../components/hubs/ActiveTripTodayBar";
import GettingStartedStrip from "../components/hubs/GettingStartedStrip";
import JournalHub from "../components/hubs/JournalHub";
import MobileTripQuickBar from "../components/hubs/MobileTripQuickBar";
import PrepareHub from "../components/hubs/PrepareHub";
import RouteConditionsDrawer from "../components/hubs/RouteConditionsDrawer";
import TripDetailsSkeleton from "../components/TripDetailsSkeleton";
import {
  buildTripTabParams,
  type HubKey,
  resolveTripTabState,
} from "../utils/tripTabs";

export default function TripDetailsPage() {
  const navigate = useNavigate();
  const { tripId } = useParams();
  const [searchParams, setSearchParams] = useSearchParams();
  const [selectedStopId, setSelectedStopId] = useState<string | null>(null);
  const [itineraryDayFilter, setItineraryDayFilter] = useState<number | null>(null);
  const [elevationCursor, setElevationCursor] = useState<MapElevationCursor | null>(null);
  const [galleryTarget, setGalleryTarget] = useState<{ placeId: string; title: string } | null>(null);

  const { data: trip, isLoading, isError, refetch } = useTrip(tripId ?? "");
  const { data: stops = [] } = useTripStops(tripId ?? "");
  const { data: budget } = useTripBudget(tripId ?? "");
  const { data: checklist } = useTripChecklist(tripId ?? "");
  const { data: accommodations = [] } = useAccommodations(tripId ?? "");
  const { data: readinessData } = useTripReadiness(tripId ?? "");
  const { data: emergencyContacts = [] } = useEmergencyContacts(tripId ?? "");
  const { data: profile } = useProfile();

  const startTripMutation = useStartTrip();
  const completeTripMutation = useCompleteTrip();
  const toggleItemMutation = useToggleChecklistItem(tripId ?? "");

  const validStops = useMemo(
    () =>
      stops.filter(
        (stop) =>
          stop.latitude !== null &&
          stop.longitude !== null &&
          (stop.latitude !== 0 || stop.longitude !== 0)
      ),
    [stops]
  );
  const mapStops = useMemo(
    () =>
      validStops.map((stop, idx) => ({
        ...stop,
        dayNumber: deriveDayNumber(stop.arrivalDate, trip?.startDate, idx),
      })),
    [validStops, trip?.startDate]
  );
  const distanceUnit: "Kilometers" | "Miles" =
    profile?.distanceUnit === "Miles" ? "Miles" : "Kilometers";
  const coverPlaceId = useMemo(() => selectCoverStopPlaceId(stops), [stops]);
  const { route } = useRoute(validStops);
  const routeDistanceKm = (route?.summary?.distanceMeters ?? 0) / 1000;

  const weatherSignature = useMemo(
    () => mapStops.map((s) => `${s.id}:${s.arrivalDate}:${s.latitude},${s.longitude}`).join("|"),
    [mapStops]
  );
  const elevationInputPoints = useMemo(
    () => downsampleRoutePath(route?.geometry?.path ?? [], mapStops, 96),
    [route?.geometry?.path, mapStops]
  );
  const elevationSignature = useMemo(
    () =>
      `${mapStops.map((s) => s.id).join(",")}|${elevationInputPoints.length}|${
        elevationInputPoints[0]?.latitude ?? 0
      }|${elevationInputPoints[elevationInputPoints.length - 1]?.latitude ?? 0}`,
    [mapStops, elevationInputPoints]
  );

  const { data: weatherData, isLoading: isLoadingWeather } = useTripWeather(
    tripId ?? "",
    weatherSignature,
    mapStops.length > 0
  );
  const { data: elevationData, isLoading: isLoadingElevation } = useTripElevation(
    tripId ?? "",
    elevationInputPoints.length >= 2 ? elevationInputPoints : undefined,
    elevationSignature,
    mapStops.length >= 1
  );

  const dayByStopId = useMemo(
    () => Object.fromEntries(mapStops.map((s) => [s.id, s.dayNumber ?? 1])),
    [mapStops]
  );
  const daySummaries = useMemo(
    () => computeDayRouteSummaries(mapStops, route?.legs ?? []),
    [mapStops, route?.legs]
  );
  const weatherByStopId = useMemo<Record<string, MapStopWeatherHint>>(() => {
    const record: Record<string, MapStopWeatherHint> = {};
    for (const item of weatherData?.items ?? []) {
      if (item.source === "Unavailable") continue;
      record[item.stopId] = {
        tempMinC: item.tempMinC,
        tempMaxC: item.tempMaxC,
        conditionLabel: item.conditionLabel,
        weatherCode: item.weatherCode,
        precipitationProbabilityPct: item.precipitationProbabilityPct,
        hasHazard: item.hazards.length > 0,
        source: item.source,
        sunrise: item.sunrise,
        sunset: item.sunset,
        daylightMinutes: item.daylightMinutes,
      };
    }
    return record;
  }, [weatherData]);
  const elevationByStopId = useMemo<Record<string, number>>(() => {
    const record: Record<string, number> = {};
    for (const pt of elevationData?.points ?? []) {
      if (pt.stopId) {
        record[pt.stopId] = pt.elevationMeters;
      }
    }
    return record;
  }, [elevationData]);

  const primaryContact = useMemo(
    () => emergencyContacts.find((c) => c.isPrimary) ?? emergencyContacts[0],
    [emergencyContacts]
  );

  const weatherSummaryStats = useMemo(() => {
    const available = weatherData?.items.filter((i) => i.source !== "Unavailable") ?? [];
    const tempMin = available.reduce<number | null>(
      (acc, d) => (d.tempMinC !== null ? (acc === null ? d.tempMinC : Math.min(acc, d.tempMinC)) : acc),
      null
    );
    const tempMax = available.reduce<number | null>(
      (acc, d) => (d.tempMaxC !== null ? (acc === null ? d.tempMaxC : Math.max(acc, d.tempMaxC)) : acc),
      null
    );
    const hazardCount = available.reduce((sum, d) => sum + d.hazards.length, 0);
    const tempSummary =
      tempMin !== null || tempMax !== null
        ? `${tempMin !== null ? Math.round(tempMin) : "—"}° – ${tempMax !== null ? Math.round(tempMax) : "—"}°C`
        : null;
    return { tempSummary, hazardCount, hasWeather: available.length > 0 };
  }, [weatherData]);

  const peakMeters = elevationData?.isAvailable ? elevationData.maxElevationMeters : null;
  const peakElevationText =
    peakMeters !== null ? formatElevationValue(peakMeters, distanceUnit) : null;
  const hasAmsRisk = peakMeters !== null && peakMeters >= 3000;

  const theme = useTheme();
  const isDark = theme.palette.mode === "dark";
  const isCompactTabs = useMediaQuery(theme.breakpoints.down("md"));

  // Resolve active 6-hub tab & sub-section (preserving backwards compatibility with legacy 10-tab links)
  const resolvedTab = resolveTripTabState(
    searchParams.get("tab"),
    searchParams.get("section"),
    trip?.status
  );
  const activeTab: HubKey = resolvedTab.hub;

  const handleTabChange = (_: React.SyntheticEvent, newTab: HubKey) => {
    setSearchParams(buildTripTabParams(newTab), { replace: true });
  };

  // Auto-scroll timeline to selected stop when clicked from map or list
  useEffect(() => {
    if (selectedStopId) {
      const el = document.getElementById(`timeline-stop-${selectedStopId}`);
      if (el) {
        el.scrollIntoView({ behavior: "smooth", block: "nearest" });
      }
    }
  }, [selectedStopId]);

  if (isLoading) {
    return <TripDetailsSkeleton />;
  }

  if (isError || !trip) {
    return (
      <ErrorState
        title="Expedition Not Found"
        message="Unable to load this expedition's details. It may have been deleted, or your network connection was interrupted."
        onRetry={() => refetch()}
        showBackToTrips={true}
      />
    );
  }

  const getStatusStyles = (status: string) => {
    switch (status) {
      case "Active":
        return {
          bg: isDark ? "rgba(20, 19, 19, 0.9)" : "rgba(5, 150, 105, 0.08)",
          color: isDark ? "#bef264" : "#059669",
          border: isDark ? "rgba(190, 242, 100, 0.4)" : "rgba(5, 150, 105, 0.3)",
          dot: isDark ? "#bef264" : "#059669",
          label: "ACTIVE / IN-FLIGHT",
          glow: isDark ? "glow-acid" : "",
        };
      case "Planning":
        return {
          bg: isDark ? "rgba(20, 19, 19, 0.9)" : "rgba(79, 70, 229, 0.08)",
          color: isDark ? "#818cf8" : "#4f46e5",
          border: isDark ? "rgba(99, 102, 241, 0.4)" : "rgba(79, 70, 229, 0.3)",
          dot: isDark ? "#6366f1" : "#4f46e5",
          label: "PLANNING / PRE-FLIGHT",
          glow: isDark ? "glow-indigo" : "",
        };
      case "Completed":
        return {
          bg: isDark ? "rgba(20, 19, 19, 0.9)" : "rgba(100, 116, 139, 0.08)",
          color: isDark ? "#94a3b8" : "#64748b",
          border: isDark ? "rgba(148, 163, 184, 0.3)" : "rgba(100, 116, 139, 0.3)",
          dot: isDark ? "#64748b" : "#64748b",
          label: "COMPLETED / ARCHIVED",
          glow: "",
        };
      default:
        return {
          bg: isDark ? "rgba(20, 19, 19, 0.9)" : "rgba(100, 116, 139, 0.08)",
          color: isDark ? "#94a3b8" : "#64748b",
          border: isDark ? "rgba(148, 163, 184, 0.3)" : "rgba(100, 116, 139, 0.3)",
          dot: "#64748b",
          label: status.toUpperCase(),
          glow: "",
        };
    }
  };

  const statusStyle = getStatusStyles(trip.status);

  // Calculate duration
  const start = new Date(trip.startDate);
  const end = new Date(trip.endDate);
  const diffDays = Math.ceil(Math.abs(end.getTime() - start.getTime()) / (1000 * 60 * 60 * 24)) || 1;

  // Readiness Score
  const overallReadinessScore = readinessData?.scorePercentage ?? 0;

  // Budget calculations
  const spentAmount = budget?.estimatedCost ?? 0;
  const targetBudget = budget?.targetBudget ?? 0;
  const budgetPercent = targetBudget > 0 ? Math.min(100, Math.round((spentAmount / targetBudget) * 100)) : 0;

  // Next Accommodation
  const nextStay = accommodations[0];

  // Checklist items preview across categories
  const allChecklistItems: ChecklistItem[] = (checklist?.categories ?? []).flatMap((c) => c.items);
  const checklistItems = allChecklistItems.slice(0, 4);

  return (
    <Box
      sx={{
        width: "100%",
        pb: trip.status === "Active" ? { xs: 10, md: 6 } : 6,
      }}
      className="animate-fade-in"
    >
      <Stack spacing={2.5}>
        {/* 1. Breadcrumbs Navigation */}
        <BreadcrumbsBar
          items={[
            { label: "Trips", to: "/trips" },
            { label: trip.name },
          ]}
        />

        {/* 2. Tactical Cockpit Header Bar (with destination cover photo banner) */}
        <Paper
          className="neo-convex"
          sx={{
            position: "relative",
            overflow: "hidden",
            p: { xs: 2, sm: 2.8 },
            borderRadius: 2.5,
            bgcolor: "background.paper",
            border: "1px solid",
            borderColor: "divider",
          }}
        >
          <PlacePhotoBanner
            placeId={coverPlaceId}
            alt={trip.name}
            maxWidth={1000}
            lazy={false}
            onClick={
              coverPlaceId
                ? () => setGalleryTarget({ placeId: coverPlaceId, title: trip.name })
                : undefined
            }
            scrim={
              isDark
                ? "linear-gradient(90deg, rgba(18, 20, 22, 0.92) 0%, rgba(18, 20, 22, 0.72) 55%, rgba(18, 20, 22, 0.85) 100%)"
                : "linear-gradient(90deg, rgba(248, 250, 252, 0.94) 0%, rgba(248, 250, 252, 0.78) 55%, rgba(248, 250, 252, 0.90) 100%)"
            }
          />
          <Stack
            direction={{ xs: "column", md: "row" }}
            spacing={2}
            sx={{ position: "relative", zIndex: 1, justifyContent: "space-between", alignItems: { xs: "flex-start", md: "center" } }}
          >
            {/* Title & Status */}
            <Box sx={{ minWidth: 0, flex: 1 }}>
              <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", mb: 0.8, flexWrap: "wrap", gap: 0.8 }}>
                <Chip
                  className={`font-mono ${statusStyle.glow}`}
                  icon={
                    <Box
                      className={trip.status === "Active" ? "pulse-telemetry" : undefined}
                      sx={{
                        width: 7,
                        height: 7,
                        borderRadius: "50%",
                        bgcolor: statusStyle.dot,
                        ml: "6px !important",
                      }}
                    />
                  }
                  label={statusStyle.label}
                  size="small"
                  sx={{
                    bgcolor: statusStyle.bg,
                    color: statusStyle.color,
                    border: `1px solid ${statusStyle.border}`,
                    fontWeight: 800,
                    fontSize: "0.68rem",
                    letterSpacing: "0.04em",
                  }}
                />

                <Typography
                  className="font-mono"
                  variant="caption"
                  sx={{ display: "flex", alignItems: "center", gap: 0.5, fontWeight: 700, color: "text.secondary", fontSize: "0.72rem" }}
                >
                  <CalendarMonthIcon sx={{ fontSize: 13, color: "primary.main" }} />
                  {formatDate(trip.startDate)} – {formatDate(trip.endDate)} ({diffDays} {diffDays === 1 ? "Day" : "Days"})
                </Typography>
              </Stack>

              <Typography
                variant="h4"
                sx={{
                  fontFamily: '"Outfit", sans-serif',
                  fontWeight: 800,
                  fontStyle: "italic",
                  color: "text.primary",
                  letterSpacing: "-0.02em",
                  lineHeight: 1.15,
                  fontSize: { xs: "1.6rem", sm: "2rem" },
                  overflow: "hidden",
                  textOverflow: "ellipsis",
                  whiteSpace: "nowrap",
                }}
              >
                {trip.name}
              </Typography>

              {trip.description && (
                <Typography
                  variant="body2"
                  sx={{
                    color: "text.secondary",
                    maxWidth: 700,
                    lineHeight: 1.4,
                    fontSize: "0.82rem",
                    mt: 0.5,
                    overflow: "hidden",
                    textOverflow: "ellipsis",
                    whiteSpace: "nowrap",
                  }}
                >
                  {trip.description}
                </Typography>
              )}
            </Box>

            {/* Action Buttons (Shrink-0 to prevent clipping) */}
            <Stack direction="row" spacing={1.2} sx={{ flexShrink: 0, alignItems: "center" }}>
              <Button
                variant="outlined"
                size="small"
                onClick={() => navigate(`/trips/${trip.id}/edit`)}
                startIcon={<EditIcon sx={{ fontSize: 14 }} />}
                sx={{
                  borderColor: "divider",
                  color: "text.secondary",
                  fontFamily: '"JetBrains Mono", monospace',
                  fontWeight: 700,
                  fontSize: "0.72rem",
                  py: 0.8,
                  "&:hover": { borderColor: "primary.main", color: "primary.main" },
                }}
              >
                Edit
              </Button>

              {trip.status === "Planning" && (
                <Button
                  variant="contained"
                  size="small"
                  startIcon={<PlayArrowIcon sx={{ fontSize: 16 }} />}
                  disabled={startTripMutation.isPending}
                  onClick={() => startTripMutation.mutate({ id: trip.id })}
                  className="glow-indigo"
                  sx={{
                    bgcolor: "#6366f1",
                    color: "#ffffff",
                    fontFamily: '"JetBrains Mono", monospace',
                    fontWeight: 800,
                    fontSize: "0.72rem",
                    letterSpacing: "0.04em",
                    textTransform: "uppercase",
                    px: 2,
                    py: 0.8,
                    whiteSpace: "nowrap",
                    "&:hover": { bgcolor: "#4f46e5" },
                  }}
                >
                  Start Expedition
                </Button>
              )}

              {trip.status === "Active" && (
                <Button
                  variant="contained"
                  size="small"
                  startIcon={<CheckCircleIcon sx={{ fontSize: 16 }} />}
                  disabled={completeTripMutation.isPending}
                  onClick={() => completeTripMutation.mutate({ id: trip.id })}
                  className={isDark ? "glow-acid" : ""}
                  sx={{
                    bgcolor: isDark ? "#bef264" : "#059669",
                    color: isDark ? "#141313" : "#ffffff",
                    fontFamily: '"JetBrains Mono", monospace',
                    fontWeight: 800,
                    fontSize: "0.72rem",
                    letterSpacing: "0.04em",
                    textTransform: "uppercase",
                    px: 2,
                    py: 0.8,
                    whiteSpace: "nowrap",
                    "&:hover": { bgcolor: isDark ? "#a3e635" : "#047857" },
                  }}
                >
                  Complete Expedition
                </Button>
              )}
            </Stack>
          </Stack>
        </Paper>

        {/* 3. Sleek Cockpit Tab Navigation Bar (Mobile / Drawer only to avoid duplicating left sidebar on desktop) */}
        {/* 3. Unified 6-Hub Navigation Bar (Desktop & Mobile) */}
        <Paper
          className="neo-convex"
          sx={{
            borderRadius: 2,
            bgcolor: "background.paper",
            border: "1px solid",
            borderColor: "divider",
          }}
        >
          <Tabs
            value={activeTab}
            onChange={handleTabChange}
            variant={isCompactTabs ? "scrollable" : "fullWidth"}
            scrollButtons="auto"
            allowScrollButtonsMobile
            aria-label="Trip navigation tabs"
            sx={{
              px: 1,
              minHeight: 46,
              "& .MuiTabs-indicator": {
                bgcolor: "primary.main",
                height: 2.5,
              },
              "& .MuiTab-root": {
                fontWeight: 600,
                fontSize: "0.82rem",
                textTransform: "none",
                minHeight: 46,
                py: 0.5,
                px: 2,
                color: "text.secondary",
                "&:hover": { color: "text.primary" },
                "&.Mui-selected": {
                  color: "primary.main",
                  fontWeight: 700,
                },
              },
            }}
          >
            <Tab icon={<DashboardIcon sx={{ fontSize: 16 }} />} iconPosition="start" label="Overview" value="overview" />
            <Tab
              icon={<AltRouteIcon sx={{ fontSize: 16 }} />}
              iconPosition="start"
              label={stops.length > 0 ? `Route (${stops.length})` : "Route"}
              value="route"
            />
            <Tab icon={<HotelIcon sx={{ fontSize: 16 }} />} iconPosition="start" label="Stays" value="stays" />
            <Tab icon={<AccountBalanceWalletIcon sx={{ fontSize: 16 }} />} iconPosition="start" label="Budget" value="budget" />
            <Tab icon={<ChecklistRtlIcon sx={{ fontSize: 16 }} />} iconPosition="start" label="Prepare" value="prepare" />
            <Tab icon={<AutoStoriesIcon sx={{ fontSize: 16 }} />} iconPosition="start" label="Journal" value="journal" />
          </Tabs>
        </Paper>

        {/* 4. Tab Panels */}
        {/* Tab 0: Authentic Stitch Overview Bento Grid */}
        {activeTab === "overview" && (
          <Stack spacing={2.5} role="tabpanel">
            {trip.status === "Active" && (
              <ActiveTripTodayBar
                stops={stops}
                primaryContact={primaryContact}
                hazardCount={weatherSummaryStats.hazardCount}
                onOpenRoute={() => setSearchParams(buildTripTabParams("route"))}
                onOpenBudget={() => setSearchParams(buildTripTabParams("budget"))}
                onOpenMemories={() => setSearchParams(buildTripTabParams("journal", "memories"))}
                onOpenContacts={() => setSearchParams(buildTripTabParams("prepare", "contacts"))}
              />
            )}

            {stops.length === 0 && (
              <GettingStartedStrip
                onAddStops={() => setSearchParams(buildTripTabParams("route"))}
                onPlanWithAi={() => navigate("/copilot")}
                onOpenStays={() => setSearchParams(buildTripTabParams("stays"))}
                onOpenChecklist={() => setSearchParams(buildTripTabParams("prepare", "checklist"))}
              />
            )}

            <OverviewConditionsStrip
              weather={weatherData}
              elevation={elevationData}
              isLoadingWeather={isLoadingWeather}
              isLoadingElevation={isLoadingElevation}
              distanceUnit={distanceUnit}
              onOpenItinerary={() => setSearchParams(buildTripTabParams("route"))}
            />

            {/* Top Row: Tactical Navigation Map + Route Timeline Side-by-Side */}
            <Grid container spacing={2.5}>
              {/* Left Column: Interactive Map Viewport with Telemetry HUD */}
              <Grid size={{ xs: 12, lg: 7 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    position: "relative",
                    borderRadius: 2.5,
                    overflow: "hidden",
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: 480,
                    display: "flex",
                    flexDirection: "column",
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={1.5}
                    sx={{
                      p: 1.5,
                      px: 2,
                      alignItems: "center",
                      justifyContent: "space-between",
                      borderBottom: "1px solid",
                      borderColor: "divider",
                      bgcolor: isDark ? "#141313" : "#F8FAFC",
                    }}
                  >
                    <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                      <TwoWheelerIcon sx={{ color: isDark ? "#bef264" : "#059669", fontSize: 18 }} />
                      <Typography variant="subtitle2" sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800, color: "text.primary", fontSize: "0.85rem" }}>
                        Tactical Navigation Display
                      </Typography>
                    </Stack>
                    <Button
                      size="small"
                      onClick={() => setSearchParams(buildTripTabParams("route"))}
                      sx={{
                        color: "primary.main",
                        fontFamily: '"JetBrains Mono", monospace',
                        fontSize: "0.68rem",
                        fontWeight: 700,
                        textTransform: "uppercase",
                      }}
                    >
                      Manage Waypoints →
                    </Button>
                  </Stack>

                  <Box sx={{ flex: 1, position: "relative", minHeight: 0 }}>
                    <RouteMap
                      stops={mapStops}
                      selectedStopId={selectedStopId}
                      onStopSelect={setSelectedStopId}
                      weatherByStopId={weatherByStopId}
                      elevationByStopId={elevationByStopId}
                      distanceUnit={distanceUnit}
                    />

                    {/* Floating Glass Telemetry HUD */}
                    <Box
                      className="glass-panel"
                      sx={{
                        position: "absolute",
                        bottom: 14,
                        left: 14,
                        zIndex: 10,
                        px: 2,
                        py: 1,
                        borderRadius: 2,
                        display: "flex",
                        gap: 2,
                        alignItems: "center",
                        bgcolor: isDark ? "rgba(20, 19, 19, 0.85)" : "rgba(255, 255, 255, 0.9)",
                        border: "1px solid",
                        borderColor: "divider",
                        boxShadow: isDark ? "0 8px 32px rgba(0, 0, 0, 0.5)" : "0 8px 24px rgba(0, 0, 0, 0.08)",
                      }}
                    >
                      <Box>
                        <Typography className="font-mono" sx={{ fontSize: "0.6rem", color: "text.secondary", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase" }}>
                          Distance
                        </Typography>
                        <Typography className="font-mono" sx={{ fontSize: "0.9rem", color: "text.primary", fontWeight: 800 }}>
                          {routeDistanceKm > 0 ? `${routeDistanceKm.toFixed(1)} km` : `${stops.length} Stops`}
                        </Typography>
                      </Box>
                      <Box sx={{ width: "1px", height: 20, bgcolor: "divider" }} />
                      <Box>
                        <Typography className="font-mono" sx={{ fontSize: "0.6rem", color: "text.secondary", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase" }}>
                          Duration
                        </Typography>
                        <Typography className="font-mono" sx={{ fontSize: "0.9rem", color: isDark ? "#bef264" : "#059669", fontWeight: 800 }}>
                          {diffDays} Days
                        </Typography>
                      </Box>
                    </Box>
                  </Box>
                </Paper>
              </Grid>

              {/* Right Column: Route Timeline Card Directly Next to Map */}
              <Grid size={{ xs: 12, lg: 5 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    p: 2.2,
                    borderRadius: 2.5,
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: 480,
                    boxSizing: "border-box",
                    display: "flex",
                    flexDirection: "column",
                  }}
                >
                  <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1.8 }}>
                    <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                      <AltRouteIcon sx={{ color: "primary.main", fontSize: 18 }} />
                      <Typography variant="subtitle1" sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800, color: "text.primary", fontSize: "0.95rem" }}>
                        Route Timeline
                      </Typography>
                      <Box
                        className="neo-inset font-mono"
                        sx={{
                          px: 1,
                          py: 0.2,
                          borderRadius: 1,
                          fontSize: "0.65rem",
                          fontWeight: 800,
                          bgcolor: isDark ? "#141313" : "#F1F5F9",
                          color: "primary.main",
                          border: "1px solid",
                          borderColor: "divider",
                        }}
                      >
                        {stops.length} Stops
                      </Box>
                    </Stack>

                    <Button
                      size="small"
                      variant="outlined"
                      onClick={() => setSearchParams(buildTripTabParams("route"))}
                      startIcon={<EditIcon sx={{ fontSize: 13 }} />}
                      sx={{
                        color: "primary.main",
                        borderColor: "primary.main",
                        fontFamily: '"JetBrains Mono", monospace',
                        fontSize: "0.68rem",
                        fontWeight: 700,
                        textTransform: "none",
                        px: 1.2,
                        py: 0.3,
                        borderRadius: 1.5,
                        "&:hover": { borderColor: "primary.dark", bgcolor: isDark ? "rgba(99, 102, 241, 0.08)" : "rgba(79, 70, 229, 0.08)" },
                      }}
                    >
                      Edit Itinerary →
                    </Button>
                  </Stack>

                  {stops.length === 0 ? (
                    <Box sx={{ flex: 1, display: "flex", alignItems: "center", justifyContent: "center", p: 3, textAlign: "center" }}>
                      <Typography variant="body2" sx={{ color: "text.secondary" }}>
                        No waypoints mapped yet. Add starting point and stops in the Itinerary tab.
                      </Typography>
                    </Box>
                  ) : (
                    <Box
                      sx={{
                        flex: 1,
                        overflowY: "auto",
                        overflowX: "hidden",
                        pr: 0.8,
                        "&::-webkit-scrollbar": {
                          width: "5px",
                        },
                        "&::-webkit-scrollbar-thumb": {
                          backgroundColor: isDark ? "rgba(255, 255, 255, 0.12)" : "rgba(0, 0, 0, 0.12)",
                          borderRadius: "4px",
                        },
                      }}
                    >
                      <Stack spacing={1.2}>
                        {stops.map((stop, idx) => {
                          const isSelected = selectedStopId === stop.id;
                          return (
                            <Box
                              key={stop.id}
                              id={`timeline-stop-${stop.id}`}
                              className={isSelected ? "neo-convex" : "neo-inset"}
                              onClick={() => setSelectedStopId(isSelected ? null : stop.id)}
                              sx={{
                                p: 1.5,
                                borderRadius: 1.5,
                                display: "flex",
                                alignItems: "center",
                                gap: 1.5,
                                bgcolor: isSelected ? (isDark ? "rgba(99, 102, 241, 0.18)" : "rgba(79, 70, 229, 0.12)") : (isDark ? "#141313" : "#F8FAFC"),
                                border: "1px solid",
                                borderColor: isSelected ? "primary.main" : "divider",
                                cursor: "pointer",
                                transition: "all 0.2s ease",
                                "&:hover": {
                                  borderColor: "primary.main",
                                  bgcolor: isSelected ? (isDark ? "rgba(99, 102, 241, 0.25)" : "rgba(79, 70, 229, 0.18)") : (isDark ? "#1c1b1f" : "#EEF2FF"),
                                },
                              }}
                            >
                              <Box
                                sx={{
                                  width: 26,
                                  height: 26,
                                  borderRadius: "50%",
                                  bgcolor: isSelected ? "primary.main" : (isDark ? "#27272a" : "#E2E8F0"),
                                  border: "1px solid",
                                  borderColor: isSelected ? "primary.main" : "divider",
                                  display: "flex",
                                  alignItems: "center",
                                  justifyContent: "center",
                                  fontSize: "0.72rem",
                                  fontWeight: 800,
                                  color: isSelected ? "#ffffff" : (isDark ? "#ffffff" : "#0F172A"),
                                  fontFamily: '"JetBrains Mono", monospace',
                                  flexShrink: 0,
                                  boxShadow: isSelected ? "0 0 10px rgba(99, 102, 241, 0.5)" : "none",
                                }}
                              >
                                {idx + 1}
                              </Box>
                              <Box sx={{ flex: 1, minWidth: 0 }}>
                                <Typography sx={{ fontWeight: 700, color: isSelected ? "primary.main" : "text.primary", fontSize: "0.82rem", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}>
                                  {stop.name}
                                  {idx === 0 && (
                                    <Box component="span" sx={{ ml: 1, fontSize: "0.62rem", bgcolor: isDark ? "#27272a" : "#E2E8F0", px: 1, py: 0.2, borderRadius: 1, color: "text.secondary" }}>
                                      Start
                                    </Box>
                                  )}
                                </Typography>
                                {(weatherByStopId[stop.id] || elevationByStopId[stop.id] !== undefined) && (
                                  <Stack direction="row" spacing={0.75} sx={{ mt: 0.25, alignItems: "center", flexWrap: "wrap" }}>
                                    {weatherByStopId[stop.id] && (
                                      <Typography
                                        className="font-mono"
                                        sx={{
                                          fontSize: "0.62rem",
                                          fontWeight: 700,
                                          color: weatherByStopId[stop.id].hasHazard ? "#f59e0b" : "#38bdf8",
                                        }}
                                      >
                                        {weatherByStopId[stop.id].tempMinC !== null ? Math.round(weatherByStopId[stop.id].tempMinC!) : "—"}° /{" "}
                                        {weatherByStopId[stop.id].tempMaxC !== null ? Math.round(weatherByStopId[stop.id].tempMaxC!) : "—"}°C
                                      </Typography>
                                    )}
                                    {elevationByStopId[stop.id] !== undefined && (
                                      <Typography
                                        className="font-mono"
                                        sx={{
                                          fontSize: "0.62rem",
                                          fontWeight: 700,
                                          color: elevationByStopId[stop.id] >= 3000 ? "#f59e0b" : "text.secondary",
                                        }}
                                      >
                                        {distanceUnit === "Miles"
                                          ? `${Math.round(elevationByStopId[stop.id] * 3.28084).toLocaleString()} ft`
                                          : `${Math.round(elevationByStopId[stop.id]).toLocaleString()} m`}
                                      </Typography>
                                    )}
                                  </Stack>
                                )}
                                {stop.notes && (
                                  <Typography
                                    title={stop.notes}
                                    className="font-mono"
                                    sx={{
                                      color: "text.secondary",
                                      fontSize: "0.68rem",
                                      whiteSpace: "nowrap",
                                      overflow: "hidden",
                                      textOverflow: "ellipsis",
                                      mt: 0.25,
                                    }}
                                  >
                                    {stop.notes}
                                  </Typography>
                                )}
                              </Box>
                              {stop.placeId && (
                                <PlacePhotoThumbnail
                                  placeId={stop.placeId}
                                  alt={stop.name}
                                  size={40}
                                  borderRadius={1.25}
                                  maxWidth={400}
                                  onClick={() =>
                                    setGalleryTarget({ placeId: stop.placeId!, title: stop.name })
                                  }
                                />
                              )}
                            </Box>
                          );
                        })}
                      </Stack>
                    </Box>
                  )}
                </Paper>
              </Grid>
            </Grid>

            {/* Bottom Row: 4-Column Expedition Telemetry Bento Grid */}
            <Grid container spacing={2.5}>
              {/* 1. Readiness Health Score Card */}
              <Grid size={{ xs: 12, sm: 6, lg: 3 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    p: 2.2,
                    borderRadius: 2.5,
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: "100%",
                    display: "flex",
                    flexDirection: "column",
                    justifyContent: "space-between",
                  }}
                >
                  <Box>
                    <Typography
                      className="font-mono"
                      sx={{ color: "text.secondary", fontSize: "0.68rem", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase", mb: 1.5 }}
                    >
                      Expedition Readiness
                    </Typography>

                    <Stack direction="row" spacing={1.8} sx={{ alignItems: "center", mb: 1.5 }}>
                      <Box sx={{ position: "relative", display: "inline-flex", alignItems: "center", justifyContent: "center" }}>
                        <CircularProgress
                          variant="determinate"
                          value={100}
                          size={54}
                          thickness={5}
                          sx={{ color: isDark ? "#27272a" : "#E2E8F0" }}
                        />
                        <CircularProgress
                          variant="determinate"
                          value={overallReadinessScore}
                          size={54}
                          thickness={5}
                          sx={{
                            color: overallReadinessScore >= 80 ? (isDark ? "#bef264" : "#059669") : (isDark ? "#fbbf24" : "#d97706"),
                            position: "absolute",
                            left: 0,
                            filter: overallReadinessScore >= 80 ? (isDark ? "drop-shadow(0 0 6px rgba(190, 242, 100, 0.5))" : "none") : "none",
                          }}
                        />
                        <Box sx={{ position: "absolute", textAlign: "center" }}>
                          <Typography className="font-mono" sx={{ fontSize: "0.78rem", fontWeight: 800, color: "text.primary" }}>
                            {overallReadinessScore}%
                          </Typography>
                        </Box>
                      </Box>

                      <Box sx={{ flex: 1, minWidth: 0 }}>
                        <Typography variant="body2" sx={{ color: "text.primary", fontWeight: 600, fontSize: "0.78rem", lineHeight: 1.3 }}>
                          {overallReadinessScore === 100
                            ? "All mission checklists nominal."
                            : "Pending pre-ride items."}
                        </Typography>
                        <Button
                          size="small"
                          onClick={() => setSearchParams(buildTripTabParams("prepare", "readiness"))}
                          sx={{ color: "primary.main", fontSize: "0.68rem", p: 0, mt: 0.3, textTransform: "none", fontWeight: 700 }}
                        >
                          Inspect Breakdown →
                        </Button>
                      </Box>
                    </Stack>
                  </Box>

                  {overallReadinessScore < 100 && (
                    <Box
                      sx={{
                        p: 1,
                        borderRadius: 1.5,
                        bgcolor: isDark ? "rgba(251, 191, 36, 0.08)" : "rgba(245, 158, 11, 0.08)",
                        border: "1px solid",
                        borderColor: isDark ? "rgba(251, 191, 36, 0.2)" : "rgba(245, 158, 11, 0.3)",
                        display: "flex",
                        alignItems: "center",
                        gap: 0.8,
                      }}
                    >
                      <WarningAmberIcon sx={{ color: isDark ? "#fbbf24" : "#b45309", fontSize: 14 }} />
                      <Typography sx={{ color: isDark ? "#fbbf24" : "#b45309", fontSize: "0.68rem", fontWeight: 600 }}>
                        Tasks require attention.
                      </Typography>
                    </Box>
                  )}
                </Paper>
              </Grid>

              {/* 2. Fuel & Expense Budget Card */}
              <Grid size={{ xs: 12, sm: 6, lg: 3 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    p: 2.2,
                    borderRadius: 2.5,
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: "100%",
                    display: "flex",
                    flexDirection: "column",
                    justifyContent: "space-between",
                  }}
                >
                  <Box>
                    <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1 }}>
                      <Typography
                        className="font-mono"
                        sx={{ color: "text.secondary", fontSize: "0.68rem", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase" }}
                      >
                        Budget Tracking
                      </Typography>
                      <Typography className="font-mono" sx={{ color: "primary.main", fontSize: "0.68rem", fontWeight: 800 }}>
                        {budgetPercent}% Used
                      </Typography>
                    </Stack>

                    <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "baseline", mb: 1 }}>
                      <Typography className="font-mono" sx={{ fontSize: "1rem", fontWeight: 800, color: "text.primary" }}>
                        {formatCurrency(spentAmount)}
                        <Box component="span" sx={{ fontSize: "0.6rem", color: "text.secondary", ml: 0.4 }}>
                          SPENT
                        </Box>
                      </Typography>
                      <Typography className="font-mono" sx={{ fontSize: "0.78rem", color: "text.secondary", fontWeight: 700 }}>
                        {targetBudget > 0 ? formatCurrency(targetBudget) : "No Target"}
                      </Typography>
                    </Stack>

                    <Box
                      className="neo-inset"
                      sx={{
                        width: "100%",
                        height: 5,
                        borderRadius: 9999,
                        overflow: "hidden",
                        bgcolor: isDark ? "#141313" : "#F1F5F9",
                        border: "1px solid",
                        borderColor: "divider",
                        mb: 1.8,
                      }}
                    >
                      <Box
                        className="glow-indigo"
                        sx={{
                          height: "100%",
                          width: `${Math.min(100, budgetPercent)}%`,
                          bgcolor: budgetPercent > 100 ? "error.main" : "primary.main",
                          borderRadius: 9999,
                        }}
                      />
                    </Box>
                  </Box>

                  <Stack direction="row" spacing={1}>
                    <Button
                      fullWidth
                      size="small"
                      onClick={() => setSearchParams({ tab: "budget" })}
                      startIcon={<LocalGasStationIcon sx={{ fontSize: 13 }} />}
                      sx={{
                        bgcolor: isDark ? "#201f1f" : "#F1F5F9",
                        border: "1px solid",
                        borderColor: "divider",
                        color: isDark ? "#bef264" : "#059669",
                        fontSize: "0.65rem",
                        fontFamily: '"JetBrains Mono", monospace',
                        fontWeight: 700,
                        py: 0.5,
                        "&:hover": { bgcolor: isDark ? "#27272a" : "#E2E8F0" },
                      }}
                    >
                      Fuel
                    </Button>
                    <Button
                      fullWidth
                      size="small"
                      onClick={() => setSearchParams({ tab: "budget" })}
                      startIcon={<ReceiptLongIcon sx={{ fontSize: 13 }} />}
                      sx={{
                        bgcolor: isDark ? "#201f1f" : "#F1F5F9",
                        border: "1px solid",
                        borderColor: "divider",
                        color: "primary.main",
                        fontSize: "0.65rem",
                        fontFamily: '"JetBrains Mono", monospace',
                        fontWeight: 700,
                        py: 0.5,
                        "&:hover": { bgcolor: isDark ? "#27272a" : "#E2E8F0" },
                      }}
                    >
                      Expense
                    </Button>
                  </Stack>
                </Paper>
              </Grid>

              {/* 3. Upcoming Stay Card */}
              <Grid size={{ xs: 12, sm: 6, lg: 3 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    p: 2.2,
                    borderRadius: 2.5,
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: "100%",
                    display: "flex",
                    flexDirection: "column",
                    justifyContent: "space-between",
                  }}
                >
                  <Box>
                    <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1 }}>
                      <Typography
                        className="font-mono"
                        sx={{ color: "text.secondary", fontSize: "0.68rem", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase" }}
                      >
                        Next Stay
                      </Typography>
                      {nextStay && (
                        <Chip
                          label={nextStay.type}
                          size="small"
                          sx={{ height: 18, fontSize: "0.6rem", bgcolor: isDark ? "#27272a" : "#F1F5F9", color: "text.secondary", border: "1px solid", borderColor: "divider", borderRadius: 1 }}
                        />
                      )}
                    </Stack>

                    {nextStay ? (
                      <Box sx={{ mt: 0.5 }}>
                        <Typography sx={{ fontWeight: 800, color: "text.primary", fontSize: "0.85rem", mb: 0.3, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}>
                          {nextStay.name}
                        </Typography>
                        <Typography className="font-mono" sx={{ color: "primary.main", fontSize: "0.7rem" }}>
                          {formatDate(nextStay.checkInDate)} – {formatDate(nextStay.checkOutDate)}
                        </Typography>
                      </Box>
                    ) : (
                      <Box sx={{ textAlign: "center", py: 0.8 }}>
                        <Typography variant="body2" sx={{ color: "text.secondary", fontSize: "0.75rem", mb: 0.5 }}>
                          No lodging booked yet.
                        </Typography>
                      </Box>
                    )}
                  </Box>

                  <Button
                    fullWidth
                    size="small"
                    onClick={() => setSearchParams(buildTripTabParams("stays"))}
                    sx={{
                      bgcolor: isDark ? "#201f1f" : "#F1F5F9",
                      border: "1px solid",
                      borderColor: "divider",
                      color: isDark ? "#bef264" : "#059669",
                      fontSize: "0.65rem",
                      fontFamily: '"JetBrains Mono", monospace',
                      fontWeight: 700,
                      py: 0.5,
                      "&:hover": { bgcolor: isDark ? "#27272a" : "#E2E8F0" },
                    }}
                  >
                    {nextStay ? "View All Lodging →" : "+ Add Stay Details"}
                  </Button>
                </Paper>
              </Grid>

              {/* 4. Critical Gear Checklist Card */}
              <Grid size={{ xs: 12, sm: 6, lg: 3 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    p: 2.2,
                    borderRadius: 2.5,
                    bgcolor: "background.paper",
                    border: "1px solid",
                    borderColor: "divider",
                    height: "100%",
                    display: "flex",
                    flexDirection: "column",
                    justifyContent: "space-between",
                  }}
                >
                  <Box>
                    <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "center", mb: 1 }}>
                      <Typography
                        className="font-mono"
                        sx={{ color: "text.secondary", fontSize: "0.68rem", fontWeight: 700, letterSpacing: "0.06em", textTransform: "uppercase" }}
                      >
                        Critical Gear
                      </Typography>
                      <Button
                        size="small"
                        onClick={() => setSearchParams(buildTripTabParams("prepare", "checklist"))}
                        sx={{ color: "primary.main", fontSize: "0.65rem", p: 0, minWidth: 0 }}
                      >
                        [{checklist?.totalItemsCount ?? 0}] All →
                      </Button>
                    </Stack>

                    {checklistItems.length === 0 ? (
                      <Typography variant="body2" sx={{ color: "text.secondary", fontSize: "0.75rem", py: 1, textAlign: "center" }}>
                        No checklist items added.
                      </Typography>
                    ) : (
                      <Stack spacing={0.6}>
                        {checklistItems.slice(0, 3).map((item: ChecklistItem) => (
                          <Box
                            key={item.id}
                            onClick={() => toggleItemMutation.mutate({ itemId: item.id, isCompleted: !item.isCompleted })}
                            sx={{
                              display: "flex",
                              alignItems: "center",
                              gap: 0.8,
                              cursor: "pointer",
                              p: 0.3,
                              borderRadius: 1,
                              "&:hover": { bgcolor: "action.hover" },
                            }}
                          >
                            <Checkbox
                              checked={item.isCompleted}
                              size="small"
                              sx={{
                                p: 0,
                                color: "text.secondary",
                                "&.Mui-checked": { color: "primary.main" },
                              }}
                            />
                            <Typography
                              className="font-mono"
                              sx={{
                                fontSize: "0.72rem",
                                color: item.isCompleted ? "text.secondary" : "text.primary",
                                textDecoration: item.isCompleted ? "line-through" : "none",
                                whiteSpace: "nowrap",
                                overflow: "hidden",
                                textOverflow: "ellipsis",
                              }}
                            >
                              {item.title}
                            </Typography>
                          </Box>
                        ))}
                      </Stack>
                    )}
                  </Box>

                  <Button
                    fullWidth
                    size="small"
                    onClick={() => setSearchParams(buildTripTabParams("prepare", "checklist"))}
                    sx={{
                      bgcolor: isDark ? "#201f1f" : "#F1F5F9",
                      border: "1px solid",
                      borderColor: "divider",
                      color: "primary.main",
                      fontSize: "0.65rem",
                      fontFamily: '"JetBrains Mono", monospace',
                      fontWeight: 700,
                      py: 0.5,
                      mt: 1,
                      "&:hover": { bgcolor: isDark ? "#27272a" : "#E2E8F0" },
                    }}
                  >
                    Open Checklist →
                  </Button>
                </Paper>
              </Grid>
            </Grid>
          </Stack>
        )}

        {/* Hub 2: Route (Map, Itinerary, Weather & Elevation) */}
        {activeTab === "route" && (
          <Stack spacing={2.5} role="tabpanel">
            {/* Top Stat Bar */}
            <RouteSummary
              summary={route?.summary}
              stopCount={validStops.length}
              distanceUnit={profile?.distanceUnit}
            />

            {/* Side-by-Side Map & Itinerary List */}
            <Grid container spacing={2.5} sx={{ alignItems: "stretch" }}>
              {/* Left Column: Route Map */}
              <Grid size={{ xs: 12, lg: 6.5 }}>
                <Paper
                  className="glass-panel neo-convex"
                  sx={{
                    height: { xs: 420, lg: 680 },
                    borderRadius: 2.5,
                    overflow: "hidden",
                    border: "1px solid",
                    borderColor: "divider",
                    bgcolor: "background.paper",
                  }}
                >
                  <RouteMap
                    stops={mapStops}
                    selectedStopId={selectedStopId}
                    onStopSelect={setSelectedStopId}
                    showControls
                    showStopPopover
                    dayFilter={itineraryDayFilter}
                    onDayFilterChange={setItineraryDayFilter}
                    weatherByStopId={weatherByStopId}
                    elevationByStopId={elevationByStopId}
                    elevationCursor={elevationCursor}
                    distanceUnit={distanceUnit}
                    renderStopPhoto={(stop) =>
                      stop.placeId ? (
                        <PlacePhotoThumbnail
                          placeId={stop.placeId}
                          alt={stop.name ?? "Stop"}
                          size="100%"
                          height={112}
                          borderRadius={0}
                          maxWidth={400}
                          showAttribution
                          lazy={false}
                          onClick={() =>
                            setGalleryTarget({
                              placeId: stop.placeId!,
                              title: stop.name ?? "Stop",
                            })
                          }
                        />
                      ) : null
                    }
                    onViewStopInTimeline={(id) => {
                      setSelectedStopId(id);
                      const el = document.getElementById(`timeline-stop-${id}`);
                      el?.scrollIntoView({ behavior: "smooth", block: "nearest" });
                    }}
                  />
                </Paper>
              </Grid>

              {/* Right Column: Waypoints List & Sequence */}
              <Grid size={{ xs: 12, lg: 5.5 }} sx={{ height: { xs: "auto", lg: 680 } }}>
                <ItinerarySection
                  tripId={trip.id}
                  selectedStopId={selectedStopId}
                  onStopSelect={setSelectedStopId}
                  routeLegs={route?.legs}
                  tripStartDate={trip.startDate}
                  tripEndDate={trip.endDate}
                  weatherByStopId={weatherByStopId}
                  elevationByStopId={elevationByStopId}
                  distanceUnit={distanceUnit}
                />
              </Grid>
            </Grid>

            {/* Progressively Disclosed Weather & Elevation Panel */}
            <RouteConditionsDrawer
              tempSummary={weatherSummaryStats.tempSummary}
              peakElevationText={peakElevationText}
              alertCount={weatherSummaryStats.hazardCount}
              hasAmsRisk={hasAmsRisk}
              hasData={
                weatherSummaryStats.hasWeather ||
                Boolean(elevationData?.isAvailable) ||
                isLoadingWeather ||
                isLoadingElevation
              }
            >
              <WeatherMatrixCard
                weather={weatherData}
                isLoading={isLoadingWeather}
                dayByStopId={dayByStopId}
                daySummaries={daySummaries}
                dayFilter={itineraryDayFilter}
                distanceUnit={distanceUnit}
                selectedStopId={selectedStopId}
                onStopSelect={setSelectedStopId}
              />
              <ElevationProfileChart
                elevation={elevationData}
                isLoading={isLoadingElevation}
                distanceUnit={distanceUnit}
                onHoverPoint={setElevationCursor}
              />
            </RouteConditionsDrawer>
          </Stack>
        )}

        {/* Hub 3: Stays */}
        {activeTab === "stays" && (
          <Box role="tabpanel">
            <AccommodationsSection
              tripId={trip.id}
              tripStartDate={trip.startDate}
              tripEndDate={trip.endDate}
            />
          </Box>
        )}

        {/* Hub 4: Budget */}
        {activeTab === "budget" && (
          <Box role="tabpanel">
            <BudgetSection
              tripId={trip.id}
              routeDistanceKm={routeDistanceKm}
              tripStatus={trip.status}
            />
          </Box>
        )}

        {/* Hub 5: Prepare (Readiness / Checklist / Documents / Safety & ICE) */}
        {resolvedTab.hub === "prepare" && (
          <PrepareHub
            tripId={trip.id}
            activeSection={resolvedTab.section}
            readinessScore={overallReadinessScore}
            onSectionChange={(section) =>
              setSearchParams(buildTripTabParams("prepare", section), { replace: true })
            }
          />
        )}

        {/* Hub 6: Journal (Summary / Memories) */}
        {resolvedTab.hub === "journal" && (
          <JournalHub
            tripId={trip.id}
            activeSection={resolvedTab.section}
            onSectionChange={(section) =>
              setSearchParams(buildTripTabParams("journal", section), { replace: true })
            }
          />
        )}
      </Stack>

      <PlacePhotoGalleryDialog
        open={galleryTarget !== null}
        placeId={galleryTarget?.placeId}
        title={galleryTarget?.title ?? ""}
        onClose={() => setGalleryTarget(null)}
      />

      {trip.status === "Active" && (
        <MobileTripQuickBar
          primaryContact={primaryContact}
          onOpenRoute={() => setSearchParams(buildTripTabParams("route"))}
          onOpenBudget={() => setSearchParams(buildTripTabParams("budget"))}
          onOpenContacts={() => setSearchParams(buildTripTabParams("prepare", "contacts"))}
        />
      )}
    </Box>
  );
}
