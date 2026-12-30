import AltRouteIcon from "@mui/icons-material/AltRoute";
import CallIcon from "@mui/icons-material/Call";
import CollectionsIcon from "@mui/icons-material/Collections";
import ReceiptLongIcon from "@mui/icons-material/ReceiptLong";
import { Box, Button, Chip, Paper, Stack, Typography, useTheme } from "@mui/material";

import type { EmergencyContact } from "@/features/contacts";
import type { TripStop } from "@/features/tripStops/types/tripStop";

interface ActiveTripTodayBarProps {
  stops: TripStop[];
  primaryContact?: EmergencyContact;
  hazardCount: number;
  onOpenRoute: () => void;
  onOpenBudget: () => void;
  onOpenMemories: () => void;
  onOpenContacts: () => void;
}

export default function ActiveTripTodayBar({
  stops,
  primaryContact,
  hazardCount,
  onOpenRoute,
  onOpenBudget,
  onOpenMemories,
  onOpenContacts,
}: ActiveTripTodayBarProps) {
  const theme = useTheme();
  const isDark = theme.palette.mode === "dark";

  const todayIso = new Date().toISOString().slice(0, 10);
  const nextStop =
    stops.find((s) => (s.arrivalDate ?? "").slice(0, 10) >= todayIso) ??
    stops[stops.length - 1];

  return (
    <Paper
      variant="outlined"
      sx={{
        p: { xs: 1.75, sm: 2 },
        borderRadius: 2.5,
        borderColor: isDark ? "rgba(190, 242, 100, 0.35)" : "rgba(5, 150, 105, 0.35)",
        bgcolor: isDark ? "rgba(190, 242, 100, 0.05)" : "rgba(5, 150, 105, 0.05)",
      }}
    >
      <Stack
        direction={{ xs: "column", md: "row" }}
        spacing={1.5}
        sx={{ alignItems: { xs: "flex-start", md: "center" }, justifyContent: "space-between" }}
      >
        <Box sx={{ minWidth: 0 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 0.35 }}>
            <Box
              className="pulse-telemetry"
              sx={{
                width: 7,
                height: 7,
                borderRadius: "50%",
                bgcolor: isDark ? "#bef264" : "#059669",
              }}
            />
            <Typography
              sx={{
                fontSize: "0.7rem",
                fontWeight: 800,
                color: isDark ? "#bef264" : "#059669",
                textTransform: "uppercase",
                letterSpacing: "0.05em",
              }}
            >
              On the Road
            </Typography>
            {hazardCount > 0 && (
              <Chip
                size="small"
                label={`${hazardCount} weather alert${hazardCount === 1 ? "" : "s"}`}
                sx={{
                  height: 20,
                  fontSize: "0.64rem",
                  fontWeight: 700,
                  bgcolor: "rgba(245, 158, 11, 0.16)",
                  color: "#f59e0b",
                }}
              />
            )}
          </Stack>
          <Typography variant="subtitle1" sx={{ fontWeight: 800 }} noWrap>
            {nextStop ? `Next stop: ${nextStop.name}` : "Add your next stop to stay on track"}
          </Typography>
        </Box>

        <Stack direction="row" spacing={0.8} sx={{ flexWrap: "wrap", rowGap: 0.75 }}>
          <Button
            size="small"
            variant="outlined"
            startIcon={<AltRouteIcon sx={{ fontSize: 15 }} />}
            onClick={onOpenRoute}
            sx={{ textTransform: "none", fontWeight: 600 }}
          >
            Route
          </Button>
          <Button
            size="small"
            variant="outlined"
            startIcon={<ReceiptLongIcon sx={{ fontSize: 15 }} />}
            onClick={onOpenBudget}
            sx={{ textTransform: "none", fontWeight: 600 }}
          >
            + Expense
          </Button>
          <Button
            size="small"
            variant="outlined"
            startIcon={<CollectionsIcon sx={{ fontSize: 15 }} />}
            onClick={onOpenMemories}
            sx={{ textTransform: "none", fontWeight: 600 }}
          >
            + Memory
          </Button>
          {primaryContact ? (
            <Button
              size="small"
              variant="contained"
              color="error"
              component="a"
              href={`tel:${primaryContact.phone}`}
              startIcon={<CallIcon sx={{ fontSize: 15 }} />}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              Call ICE
            </Button>
          ) : (
            <Button
              size="small"
              variant="text"
              color="error"
              startIcon={<CallIcon sx={{ fontSize: 15 }} />}
              onClick={onOpenContacts}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              Add ICE
            </Button>
          )}
        </Stack>
      </Stack>
    </Paper>
  );
}
