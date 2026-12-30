import AddLocationAltIcon from "@mui/icons-material/AddLocationAlt";
import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import ChecklistRtlIcon from "@mui/icons-material/ChecklistRtl";
import HotelIcon from "@mui/icons-material/Hotel";
import { Box, Button, Paper, Stack, Typography } from "@mui/material";

interface GettingStartedStripProps {
  onAddStops: () => void;
  onPlanWithAi: () => void;
  onOpenStays: () => void;
  onOpenChecklist: () => void;
}

export default function GettingStartedStrip({
  onAddStops,
  onPlanWithAi,
  onOpenStays,
  onOpenChecklist,
}: GettingStartedStripProps) {
  const steps = [
    {
      num: "1",
      title: "Map your stops",
      subtitle: "Add waypoints manually or draft the route with AI.",
      icon: <AddLocationAltIcon sx={{ fontSize: 18, color: "primary.main" }} />,
      action: (
        <Stack direction="row" spacing={0.75}>
          <Button size="small" variant="contained" onClick={onAddStops} sx={{ textTransform: "none", fontWeight: 700, fontSize: "0.74rem" }}>
            Add stops
          </Button>
          <Button
            size="small"
            variant="outlined"
            startIcon={<AutoAwesomeIcon sx={{ fontSize: 14 }} />}
            onClick={onPlanWithAi}
            sx={{ textTransform: "none", fontWeight: 600, fontSize: "0.74rem" }}
          >
            AI Copilot
          </Button>
        </Stack>
      ),
    },
    {
      num: "2",
      title: "Add stays & fuel",
      subtitle: "Track hotels, budget target, and fuel estimate.",
      icon: <HotelIcon sx={{ fontSize: 18, color: "text.secondary" }} />,
      action: (
        <Button size="small" variant="text" onClick={onOpenStays} sx={{ textTransform: "none", fontWeight: 600, fontSize: "0.74rem", px: 0 }}>
          Open Stays →
        </Button>
      ),
    },
    {
      num: "3",
      title: "Pack & prep",
      subtitle: "Check gear, permits, and emergency contacts.",
      icon: <ChecklistRtlIcon sx={{ fontSize: 18, color: "text.secondary" }} />,
      action: (
        <Button size="small" variant="text" onClick={onOpenChecklist} sx={{ textTransform: "none", fontWeight: 600, fontSize: "0.74rem", px: 0 }}>
          Open Checklist →
        </Button>
      ),
    },
  ];

  return (
    <Paper
      variant="outlined"
      sx={{
        p: { xs: 2, sm: 2.5 },
        borderRadius: 2.5,
        bgcolor: "background.paper",
        borderColor: "divider",
      }}
    >
      <Typography variant="subtitle1" sx={{ fontWeight: 800, mb: 0.4 }}>
        Get your trip started
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        Three quick steps and everything else fills in automatically.
      </Typography>

      <Stack direction={{ xs: "column", md: "row" }} spacing={2}>
        {steps.map((step) => (
          <Box
            key={step.num}
            sx={{
              flex: 1,
              p: 1.75,
              borderRadius: 2,
              bgcolor: "action.hover",
              display: "flex",
              flexDirection: "column",
              justifyContent: "space-between",
              gap: 1.25,
            }}
          >
            <Box>
              <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 0.5 }}>
                <Typography
                  sx={{
                    width: 22,
                    height: 22,
                    borderRadius: "50%",
                    bgcolor: step.num === "1" ? "primary.main" : "divider",
                    color: step.num === "1" ? "#ffffff" : "text.primary",
                    fontSize: "0.72rem",
                    fontWeight: 800,
                    display: "inline-flex",
                    alignItems: "center",
                    justifyContent: "center",
                  }}
                >
                  {step.num}
                </Typography>
                {step.icon}
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                  {step.title}
                </Typography>
              </Stack>
              <Typography variant="caption" color="text.secondary">
                {step.subtitle}
              </Typography>
            </Box>
            <Box>{step.action}</Box>
          </Box>
        ))}
      </Stack>
    </Paper>
  );
}
