import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import EditNoteIcon from "@mui/icons-material/EditNote";
import InfoOutlinedIcon from "@mui/icons-material/InfoOutlined";
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Grid,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import { useState } from "react";

import { COPILOT_INSPIRATION_CHIPS } from "../constants/copilotPrompts";
import {
  COPILOT_MAX_PROMPT_LENGTH,
  generatePromptSchema,
} from "../schemas/copilotSchemas";
import type { GenerateExpeditionDraftRequest } from "../types/copilot";

interface CopilotPromptPanelProps {
  prompt: string;
  onPromptChange: (value: string) => void;
  onSubmit: (request: GenerateExpeditionDraftRequest) => void;
  onSwitchToManual: () => void;
  isCopilotEnabled: boolean;
  isStatusLoading: boolean;
  isSubmitting: boolean;
  defaultCurrencyCode?: string;
  defaultVehicleName?: string | null;
  defaultMileage?: number | null;
}

export function CopilotPromptPanel({
  prompt,
  onPromptChange,
  onSubmit,
  onSwitchToManual,
  isCopilotEnabled,
  isStatusLoading,
  isSubmitting,
  defaultCurrencyCode = "INR",
  defaultVehicleName,
  defaultMileage,
}: CopilotPromptPanelProps) {
  const [showAdvanced, setShowAdvanced] = useState(false);
  const [preferredStartDate, setPreferredStartDate] = useState("");
  const [targetBudget, setTargetBudget] = useState("");
  const [vehicleMileage, setVehicleMileage] = useState(
    defaultMileage ? String(defaultMileage) : ""
  );
  const [fuelPrice, setFuelPrice] = useState("");
  const [validationError, setValidationError] = useState<string | null>(null);

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();

    const parsedMileage =
      vehicleMileage.trim() !== "" ? Number(vehicleMileage) : null;
    const parsedFuelPrice = fuelPrice.trim() !== "" ? Number(fuelPrice) : null;
    const parsedBudget =
      targetBudget.trim() !== "" ? Number(targetBudget) : null;

    const result = generatePromptSchema.safeParse({
      prompt,
      preferredStartDate: preferredStartDate || null,
      targetBudget: parsedBudget,
      vehicleMileageKmPerLitre: parsedMileage,
      fuelPricePerLitre: parsedFuelPrice,
    });

    if (!result.success) {
      setValidationError(
        result.error.issues[0]?.message ?? "Please review your prompt input."
      );
      return;
    }

    setValidationError(null);
    onSubmit({
      prompt: result.data.prompt,
      preferredStartDate: result.data.preferredStartDate || null,
      targetBudget: result.data.targetBudget ?? null,
      vehicleMileageKmPerLitre: result.data.vehicleMileageKmPerLitre ?? null,
      fuelPricePerLitre: result.data.fuelPricePerLitre ?? null,
    });
  };

  return (
    <Paper
      className="neo-convex"
      sx={{
        p: { xs: 2.5, sm: 3.5 },
        borderRadius: 3,
        bgcolor: "background.paper",
        border: "1px solid",
        borderColor: "divider",
      }}
    >
      <form onSubmit={handleSubmit}>
        <Stack spacing={2.5}>
          <Stack
            direction={{ xs: "column", sm: "row" }}
            sx={{
              justifyContent: "space-between",
              alignItems: { xs: "flex-start", sm: "center" },
              gap: 1.5,
            }}
          >
            <Box>
              <Typography
                variant="h5"
                sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800 }}
              >
                Describe Your Expedition
              </Typography>
              <Typography variant="body2" sx={{ color: "text.secondary" }}>
                Tell RidePlanner where, how long, and how you want to ride. You
                can review and edit every stop before saving.
              </Typography>
            </Box>

            <Chip
              size="small"
              icon={<InfoOutlinedIcon sx={{ fontSize: 15 }} />}
              label={`Defaults: ${defaultCurrencyCode}${
                defaultVehicleName ? ` • ${defaultVehicleName}` : ""
              }${defaultMileage ? ` (${defaultMileage} km/L)` : ""}`}
              variant="outlined"
              sx={{
                fontFamily: '"JetBrains Mono", monospace',
                fontSize: "0.7rem",
              }}
            />
          </Stack>

          {!isStatusLoading && !isCopilotEnabled && (
            <Alert
              severity="info"
              action={
                <Button
                  color="inherit"
                  size="small"
                  onClick={onSwitchToManual}
                  sx={{ fontWeight: 700, textTransform: "none" }}
                >
                  Create Manually
                </Button>
              }
            >
              AI Expedition Copilot is currently disabled or unconfigured on this
              server. Manual expedition creation remains fully available.
            </Alert>
          )}

          {/* Quick-start inspiration chips */}
          <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", gap: 1 }}>
            {COPILOT_INSPIRATION_CHIPS.map((chip) => (
              <Chip
                key={chip.label}
                label={chip.label}
                clickable
                variant="outlined"
                onClick={() => {
                  onPromptChange(chip.prompt);
                  setValidationError(null);
                }}
                sx={{
                  fontFamily: '"JetBrains Mono", monospace',
                  fontSize: "0.72rem",
                  borderColor: "divider",
                }}
              />
            ))}
          </Stack>

          <TextField
            label="Expedition Prompt"
            placeholder="e.g. I have 5 days in June. Ride my Himalayan 450 from Delhi to Ladakh via Manali, stay in budget homestays, budget around 25000 INR."
            multiline
            rows={4}
            fullWidth
            value={prompt}
            onChange={(e) => {
              onPromptChange(e.target.value);
              if (validationError) setValidationError(null);
            }}
            error={Boolean(validationError)}
            helperText={
              validationError ??
              `${prompt.trim().length} / ${COPILOT_MAX_PROMPT_LENGTH} characters`
            }
            disabled={isSubmitting}
          />

          <Box>
            <Button
              type="button"
              size="small"
              onClick={() => setShowAdvanced((prev) => !prev)}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              {showAdvanced
                ? "Hide Optional Dates & Fuel Hints"
                : "+ Optional Dates, Budget & Fuel Hints"}
            </Button>

            <Collapse in={showAdvanced}>
              <Grid container spacing={2} sx={{ mt: 0.5 }}>
                <Grid size={{ xs: 12, sm: 3 }}>
                  <TextField
                    label="Preferred Start Date"
                    type="date"
                    fullWidth
                    size="small"
                    value={preferredStartDate}
                    onChange={(e) => setPreferredStartDate(e.target.value)}
                    slotProps={{ inputLabel: { shrink: true } }}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 3 }}>
                  <TextField
                    label={`Target Budget (${defaultCurrencyCode})`}
                    type="number"
                    fullWidth
                    size="small"
                    value={targetBudget}
                    onChange={(e) => setTargetBudget(e.target.value)}
                    slotProps={{ inputLabel: { shrink: true } }}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 3 }}>
                  <TextField
                    label="Mileage (km/L)"
                    type="number"
                    fullWidth
                    size="small"
                    value={vehicleMileage}
                    onChange={(e) => setVehicleMileage(e.target.value)}
                    slotProps={{ inputLabel: { shrink: true } }}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 3 }}>
                  <TextField
                    label={`Fuel Price (${defaultCurrencyCode}/L)`}
                    type="number"
                    fullWidth
                    size="small"
                    value={fuelPrice}
                    onChange={(e) => setFuelPrice(e.target.value)}
                    slotProps={{ inputLabel: { shrink: true } }}
                  />
                </Grid>
              </Grid>
            </Collapse>
          </Box>

          <Stack
            direction={{ xs: "column", sm: "row" }}
            spacing={1.5}
            sx={{ justifyContent: "space-between", alignItems: "center" }}
          >
            <Button
              type="button"
              variant="outlined"
              startIcon={<EditNoteIcon />}
              onClick={onSwitchToManual}
              disabled={isSubmitting}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              Create Manually Instead
            </Button>

            <Button
              type="submit"
              variant="contained"
              startIcon={<AutoAwesomeIcon />}
              disabled={isSubmitting || (!isStatusLoading && !isCopilotEnabled)}
              className="glow-indigo"
              sx={{
                bgcolor: "#6366f1",
                color: "#ffffff",
                fontFamily: '"JetBrains Mono", monospace',
                fontWeight: 800,
                fontSize: "0.78rem",
                px: 3,
                py: 1.1,
                "&:hover": { bgcolor: "#4f46e5" },
              }}
            >
              {isSubmitting ? "Generating..." : "Generate Expedition Draft"}
            </Button>
          </Stack>
        </Stack>
      </form>
    </Paper>
  );
}
