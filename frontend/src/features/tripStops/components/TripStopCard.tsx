import BedtimeIcon from "@mui/icons-material/Bedtime";
import CalendarTodayIcon from "@mui/icons-material/CalendarToday";
import DeleteIcon from "@mui/icons-material/Delete";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import EditIcon from "@mui/icons-material/Edit";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import NotesIcon from "@mui/icons-material/Notes";
import TerrainIcon from "@mui/icons-material/Terrain";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import WbSunnyIcon from "@mui/icons-material/WbSunny";
import {
  Box,
  Card,
  CardContent,
  Chip,
  IconButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Stack,
  Typography,
} from "@mui/material";
import { forwardRef, useState } from "react";

import { PlacePhotoGalleryDialog, PlacePhotoThumbnail } from "@/features/routeIntelligence";
import type { MapStopWeatherHint } from "@/shared/maps/types/map";
import { formatDate } from "@/shared/utils/date";

import type { TripStop } from "../types/tripStop";
import { getStayDurationInfo } from "../utils/stayDurationUtils";
import TripStopCategoryChip from "./TripStopCategoryChip";

type TripStopCardProps = {
  stop: TripStop;
  index?: number;
  onEdit: (stop: TripStop) => void;
  onDelete: (stop: TripStop) => void;
  dragHandleProps?: Record<string, unknown>;
  selected?: boolean;
  onStopSelect?: (stopId: string) => void;
  weather?: MapStopWeatherHint;
  elevationMeters?: number | null;
  distanceUnit?: "Kilometers" | "Miles";
};

const TripStopCard = forwardRef<HTMLDivElement, TripStopCardProps>(
  (
    {
      stop,
      onEdit,
      onDelete,
      dragHandleProps,
      selected = false,
      onStopSelect,
      weather,
      elevationMeters,
      distanceUnit = "Kilometers",
    },
    ref
  ) => {
    const [anchorEl, setAnchorEl] = useState<null | HTMLElement>(null);
    const [galleryOpen, setGalleryOpen] = useState(false);

    const open = Boolean(anchorEl);
    const menuId = `stop-menu-${stop.id}`;
    const buttonId = `stop-menu-button-${stop.id}`;

    const stayInfo = getStayDurationInfo(stop.arrivalDate, stop.departureDate);

    const handleMenuOpen = (event: React.MouseEvent<HTMLElement>) => {
      event.stopPropagation();
      setAnchorEl(event.currentTarget);
    };

    const handleMenuClose = () => {
      setAnchorEl(null);
    };

    return (
      <Card
        ref={ref}
        component="article"
        aria-label={`Trip stop: ${stop.name}`}
        onClick={() => onStopSelect?.(stop.id)}
        className="neo-convex"
        sx={{
          borderRadius: 2.5,
          cursor: "pointer",
          borderLeft: "4px solid",
          borderLeftColor: selected ? "primary.main" : "divider",
          bgcolor: (theme) => theme.palette.mode === "dark" ? (selected ? "#201f1f" : "background.paper") : (selected ? "#EEF2FF" : "background.paper"),
          border: "1px solid",
          borderColor: selected ? "primary.main" : "divider",
          boxShadow: selected ? "0 0 16px rgba(99, 102, 241, 0.3)" : "none",
          transition: "all 0.2s ease-in-out",
          "&:hover": {
            borderColor: selected ? "primary.main" : "primary.light",
            transform: "translateY(-1px)",
          },
        }}
      >
        <CardContent
          sx={{
            p: { xs: 2, sm: 2.2 },
            "&:last-child": {
              pb: { xs: 2, sm: 2.2 },
            },
          }}
        >
          <Stack spacing={1.2}>
            {/* Category & Menu Header */}
            <Stack
              direction="row"
              sx={{
                justifyContent: "space-between",
                alignItems: "center",
              }}
            >
              <Stack
                direction="row"
                spacing={1}
                sx={{
                  alignItems: "center",
                  flexWrap: "wrap",
                  gap: 0.5,
                }}
              >
                {dragHandleProps && (
                  <Box
                    tabIndex={0}
                    role="button"
                    {...dragHandleProps}
                    onClick={(e) => e.stopPropagation()}
                    sx={{
                      display: "flex",
                      alignItems: "center",
                      cursor: "grab",
                      color: "text.secondary",
                      "&:active": {
                        cursor: "grabbing",
                      },
                      p: 0.4,
                      borderRadius: 1,
                      "&:hover": {
                        bgcolor: "action.hover",
                        color: "text.primary",
                      },
                    }}
                    aria-label={`Reorder ${stop.name}. Press Space or Enter to drag.`}
                  >
                    <DragIndicatorIcon sx={{ fontSize: 18 }} />
                  </Box>
                )}

                <TripStopCategoryChip category={stop.category} />

                {stayInfo.isOvernight ? (
                  <Chip
                    icon={<BedtimeIcon sx={{ fontSize: "0.8rem !important", color: "#818cf8 !important" }} />}
                    label={stayInfo.label}
                    size="small"
                    sx={{
                      height: 22,
                      fontSize: "0.68rem",
                      fontWeight: 700,
                      bgcolor: "rgba(99, 102, 241, 0.15)",
                      color: "#818cf8",
                      border: "1px solid rgba(99, 102, 241, 0.3)",
                      fontFamily: '"JetBrains Mono", monospace',
                    }}
                  />
                ) : (
                  <Chip
                    icon={<WbSunnyIcon sx={{ fontSize: "0.8rem !important", color: "#fbbf24 !important" }} />}
                    label={stayInfo.label}
                    size="small"
                    sx={{
                      height: 22,
                      fontSize: "0.68rem",
                      fontWeight: 700,
                      bgcolor: "rgba(251, 191, 36, 0.12)",
                      color: "#fbbf24",
                      border: "1px solid rgba(251, 191, 36, 0.3)",
                      fontFamily: '"JetBrains Mono", monospace',
                    }}
                  />
                )}
              </Stack>

              <IconButton
                id={buttonId}
                size="small"
                onClick={handleMenuOpen}
                aria-label={`Waypoint actions for ${stop.name}`}
                aria-controls={open ? menuId : undefined}
                aria-haspopup="true"
                aria-expanded={open ? "true" : undefined}
                sx={{
                  color: "text.secondary",
                  "&:hover": { color: "text.primary", bgcolor: "action.hover" },
                }}
              >
                <MoreVertIcon sx={{ fontSize: 18 }} />
              </IconButton>
            </Stack>

            {/* Stop Title, Location & Lazy Photo Thumbnail */}
            <Stack direction="row" spacing={1.25} sx={{ alignItems: "flex-start", justifyContent: "space-between" }}>
              <Box sx={{ minWidth: 0, flex: 1 }}>
                <Typography
                  variant="subtitle1"
                  sx={{
                    fontFamily: '"Outfit", sans-serif',
                    fontWeight: 800,
                    color: "text.primary",
                    lineHeight: 1.25,
                  }}
                >
                  {stop.name}
                </Typography>

                {stop.formattedAddress && (
                  <Typography variant="caption" sx={{ color: "text.secondary", mt: 0.3, display: "block" }}>
                    {stop.formattedAddress}
                  </Typography>
                )}
              </Box>

              {stop.placeId && (
                <PlacePhotoThumbnail
                  placeId={stop.placeId}
                  alt={stop.name}
                  size={52}
                  borderRadius={1.75}
                  maxWidth={400}
                  onClick={() => setGalleryOpen(true)}
                />
              )}
            </Stack>

            {/* Arrival & Departure Times Bar */}
            <Box
              className="neo-inset"
              sx={{
                display: "flex",
                flexWrap: "wrap",
                gap: 1.5,
                p: 1.2,
                borderRadius: 1.5,
                bgcolor: (theme) => theme.palette.mode === "dark" ? "#141313" : "#F8FAFC",
                border: "1px solid",
                borderColor: "divider",
                alignItems: "center",
              }}
            >
              {stop.arrivalDate && (
                <Stack direction="row" spacing={0.6} sx={{ alignItems: "center" }}>
                  <CalendarTodayIcon sx={{ fontSize: 13, color: "primary.main" }} />
                  <Typography className="font-mono" sx={{ fontSize: "0.72rem", color: "text.secondary", fontWeight: 700 }}>
                    Arr: {formatDate(stop.arrivalDate)}
                  </Typography>
                </Stack>
              )}

              {stop.departureDate && (
                <Stack direction="row" spacing={0.6} sx={{ alignItems: "center" }}>
                  <CalendarTodayIcon sx={{ fontSize: 13, color: (theme) => theme.palette.mode === "dark" ? "#bef264" : "#059669" }} />
                  <Typography className="font-mono" sx={{ fontSize: "0.72rem", color: "text.secondary", fontWeight: 700 }}>
                    Dep: {formatDate(stop.departureDate)}
                  </Typography>
                </Stack>
              )}
            </Box>

            {/* Compact Route Intelligence Summary Pills */}
            {(weather || (elevationMeters !== null && elevationMeters !== undefined)) && (
              <Stack direction="row" spacing={0.6} sx={{ flexWrap: "wrap", rowGap: 0.5, alignItems: "center" }}>
                {weather && (weather.tempMinC !== null || weather.tempMaxC !== null) && (
                  <Chip
                    size="small"
                    icon={
                      weather.hasHazard ? (
                        <WarningAmberIcon sx={{ fontSize: "0.78rem !important" }} />
                      ) : (
                        <WbSunnyIcon sx={{ fontSize: "0.78rem !important" }} />
                      )
                    }
                    label={`${weather.tempMinC !== null ? Math.round(weather.tempMinC) : "—"}° / ${weather.tempMaxC !== null ? Math.round(weather.tempMaxC) : "—"}°C${weather.conditionLabel ? ` · ${weather.conditionLabel}` : ""}`}
                    sx={{
                      height: 20,
                      fontSize: "0.64rem",
                      fontWeight: 700,
                      fontFamily: '"JetBrains Mono", monospace',
                      bgcolor: weather.hasHazard ? "rgba(245,158,11,0.16)" : "rgba(56,189,248,0.12)",
                      color: weather.hasHazard ? "#f59e0b" : "#38bdf8",
                      border: "1px solid",
                      borderColor: weather.hasHazard ? "rgba(245,158,11,0.35)" : "rgba(56,189,248,0.28)",
                    }}
                  />
                )}
                {elevationMeters !== null && elevationMeters !== undefined && (
                  <Chip
                    size="small"
                    icon={<TerrainIcon sx={{ fontSize: "0.78rem !important" }} />}
                    label={
                      distanceUnit === "Miles"
                        ? `${Math.round(elevationMeters * 3.28084).toLocaleString()} ft`
                        : `${Math.round(elevationMeters).toLocaleString()} m`
                    }
                    sx={{
                      height: 20,
                      fontSize: "0.64rem",
                      fontWeight: 700,
                      fontFamily: '"JetBrains Mono", monospace',
                      bgcolor: elevationMeters >= 3000 ? "rgba(245,158,11,0.14)" : "action.hover",
                      color: elevationMeters >= 3000 ? "#f59e0b" : "text.secondary",
                      border: "1px solid",
                      borderColor: elevationMeters >= 3000 ? "rgba(245,158,11,0.35)" : "divider",
                    }}
                  />
                )}
              </Stack>
            )}

            {/* Notes */}
            {stop.notes && (
              <Stack direction="row" spacing={0.8} sx={{ alignItems: "flex-start", mt: 0.5 }}>
                <NotesIcon sx={{ fontSize: 14, color: "text.secondary", mt: 0.2 }} />
                <Typography
                  variant="caption"
                  sx={{
                    color: "text.secondary",
                    fontStyle: "italic",
                    lineHeight: 1.4,
                  }}
                >
                  {stop.notes}
                </Typography>
              </Stack>
            )}
          </Stack>
        </CardContent>

        <Menu
          id={menuId}
          anchorEl={anchorEl}
          open={open}
          onClose={handleMenuClose}
          slotProps={{
            paper: {
              sx: {
                bgcolor: "background.paper",
                border: "1px solid",
                borderColor: "divider",
                boxShadow: (theme) => theme.palette.mode === "dark" ? "0 10px 30px rgba(0, 0, 0, 0.8)" : "0 10px 25px rgba(0, 0, 0, 0.08)",
              },
            },
            list: {
              "aria-labelledby": buttonId,
            },
          }}
          anchorOrigin={{
            vertical: "bottom",
            horizontal: "right",
          }}
          transformOrigin={{
            vertical: "top",
            horizontal: "right",
          }}
        >
          <MenuItem
            onClick={(e) => {
              e.stopPropagation();
              handleMenuClose();
              onEdit(stop);
            }}
            sx={{ color: "text.primary" }}
          >
            <ListItemIcon sx={{ color: "primary.main" }}>
              <EditIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText>Edit Waypoint</ListItemText>
          </MenuItem>

          <MenuItem
            onClick={(e) => {
              e.stopPropagation();
              handleMenuClose();
              onDelete(stop);
            }}
            sx={{ color: "error.main" }}
          >
            <ListItemIcon sx={{ color: "error.main" }}>
              <DeleteIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText>Delete Waypoint</ListItemText>
          </MenuItem>
        </Menu>

        {stop.placeId && (
          <PlacePhotoGalleryDialog
            open={galleryOpen}
            placeId={stop.placeId}
            title={stop.name}
            onClose={() => setGalleryOpen(false)}
          />
        )}
      </Card>
    );
  }
);

TripStopCard.displayName = "TripStopCard";

export default TripStopCard;
