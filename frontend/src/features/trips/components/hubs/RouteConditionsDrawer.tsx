import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import TerrainIcon from "@mui/icons-material/Terrain";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import { Box, Chip, Collapse, Paper, Stack, Typography } from "@mui/material";
import { useState } from "react";

interface RouteConditionsDrawerProps {
  tempSummary: string | null;
  peakElevationText: string | null;
  alertCount: number;
  hasAmsRisk: boolean;
  hasData: boolean;
  defaultExpanded?: boolean;
  children: React.ReactNode;
}

export default function RouteConditionsDrawer({
  tempSummary,
  peakElevationText,
  alertCount,
  hasAmsRisk,
  hasData,
  defaultExpanded = false,
  children,
}: RouteConditionsDrawerProps) {
  const [expanded, setExpanded] = useState(defaultExpanded);

  if (!hasData) {
    return null;
  }

  const summaryParts = [tempSummary, peakElevationText ? `Peak ${peakElevationText}` : null].filter(
    Boolean
  );
  const showWarning = alertCount > 0 || hasAmsRisk;

  return (
    <Paper
      variant="outlined"
      sx={{
        borderRadius: 2.5,
        borderColor: "divider",
        bgcolor: "background.paper",
        overflow: "hidden",
      }}
    >
      <Box
        component="button"
        type="button"
        aria-expanded={expanded}
        onClick={() => setExpanded((prev) => !prev)}
        sx={{
          width: "100%",
          display: "flex",
          alignItems: "center",
          justifyContent: "space-between",
          gap: 1.5,
          px: 2,
          py: 1.35,
          border: "none",
          bgcolor: "transparent",
          color: "text.primary",
          cursor: "pointer",
          textAlign: "left",
          transition: "background-color 0.15s ease",
          "&:hover": { bgcolor: "action.hover" },
        }}
      >
        <Stack direction="row" spacing={1.25} sx={{ alignItems: "center", flexWrap: "wrap", rowGap: 0.5 }}>
          <TerrainIcon sx={{ fontSize: 18, color: "primary.main" }} />
          <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
            Weather &amp; Elevation
          </Typography>

          {summaryParts.length > 0 && (
            <Typography variant="body2" color="text.secondary" sx={{ fontSize: "0.78rem" }}>
              {summaryParts.join(" · ")}
            </Typography>
          )}

          {showWarning && (
            <Chip
              size="small"
              icon={<WarningAmberIcon sx={{ fontSize: "0.8rem !important" }} />}
              label={
                hasAmsRisk && alertCount > 0
                  ? `AMS & ${alertCount} alert${alertCount === 1 ? "" : "s"}`
                  : hasAmsRisk
                    ? "High altitude"
                    : `${alertCount} alert${alertCount === 1 ? "" : "s"}`
              }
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

        <Stack direction="row" spacing={0.5} sx={{ alignItems: "center", flexShrink: 0, color: "text.secondary" }}>
          <Typography variant="caption" sx={{ fontWeight: 600 }}>
            {expanded ? "Hide" : "Show"}
          </Typography>
          {expanded ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
        </Stack>
      </Box>

      <Collapse in={expanded} timeout="auto" unmountOnExit>
        <Box sx={{ px: 2, pb: 2, pt: 0.5 }}>
          <Stack spacing={2}>{children}</Stack>
        </Box>
      </Collapse>
    </Paper>
  );
}
