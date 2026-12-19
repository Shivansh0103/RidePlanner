import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import CloseIcon from "@mui/icons-material/Close";
import {
  Box,
  Button,
  LinearProgress,
  Paper,
  Stack,
  Step,
  StepLabel,
  Stepper,
  Typography,
} from "@mui/material";
import { useEffect, useState } from "react";

interface CopilotLoadingStepperProps {
  mode: "generate" | "refine";
  onCancel: () => void;
}

const GENERATE_STEPS = [
  "Interpreting expedition intent",
  "Resolving stops with Google Places",
  "Calculating deterministic route & fuel context",
];

const REFINE_STEPS = [
  "Applying refinement instructions",
  "Re-verifying route stops with Google Places",
  "Updating deterministic route & fuel context",
];

export function CopilotLoadingStepper({
  mode,
  onCancel,
}: CopilotLoadingStepperProps) {
  const [activeStep, setActiveStep] = useState(0);
  const steps = mode === "generate" ? GENERATE_STEPS : REFINE_STEPS;

  useEffect(() => {
    const timer1 = window.setTimeout(() => setActiveStep(1), 2200);
    const timer2 = window.setTimeout(() => setActiveStep(2), 5500);
    return () => {
      window.clearTimeout(timer1);
      window.clearTimeout(timer2);
    };
  }, [mode]);

  return (
    <Paper
      className="neo-convex"
      role="status"
      aria-live="polite"
      sx={{
        p: { xs: 2.5, sm: 3.5 },
        borderRadius: 3,
        bgcolor: "background.paper",
        border: "1px solid",
        borderColor: "divider",
      }}
    >
      <Stack spacing={2.5}>
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "center", gap: 2 }}
        >
          <Stack direction="row" spacing={1.5} sx={{ alignItems: "center" }}>
            <Box
              sx={{
                width: 40,
                height: 40,
                borderRadius: 2,
                bgcolor: "rgba(99, 102, 241, 0.14)",
                color: "primary.main",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <AutoAwesomeIcon />
            </Box>
            <Box>
              <Typography
                variant="h6"
                sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800 }}
              >
                {mode === "generate"
                  ? "Drafting Your Expedition Blueprint..."
                  : "Refining Your Expedition Draft..."}
              </Typography>
              <Typography variant="caption" sx={{ color: "text.secondary" }}>
                Indicative progress — RidePlanner verifies all locations server-side before presenting your draft.
              </Typography>
            </Box>
          </Stack>

          <Button
            variant="outlined"
            size="small"
            color="inherit"
            startIcon={<CloseIcon sx={{ fontSize: 16 }} />}
            onClick={onCancel}
            sx={{ textTransform: "none", fontWeight: 700 }}
          >
            Cancel
          </Button>
        </Stack>

        <LinearProgress sx={{ borderRadius: 2, height: 6 }} />

        <Stepper activeStep={activeStep} alternativeLabel>
          {steps.map((label) => (
            <Step key={label}>
              <StepLabel>{label}</StepLabel>
            </Step>
          ))}
        </Stepper>
      </Stack>
    </Paper>
  );
}
