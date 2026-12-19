import ArrowDownwardIcon from "@mui/icons-material/ArrowDownward";
import ArrowUpwardIcon from "@mui/icons-material/ArrowUpward";
import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import DeleteIcon from "@mui/icons-material/Delete";
import EditNoteIcon from "@mui/icons-material/EditNote";
import HotelIcon from "@mui/icons-material/Hotel";
import LocalGasStationIcon from "@mui/icons-material/LocalGasStation";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Grid,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import { useState } from "react";

import type { AccommodationType } from "@/features/accommodations/types/accommodation";
import { PlaceAutocomplete } from "@/shared/maps";
import type { PlaceLocation } from "@/shared/maps/types/place";

import {
  draftMetadataSchema,
  refineInstructionSchema,
} from "../schemas/copilotSchemas";
import type {
  DraftStopCategory,
  ExpeditionDraftDto,
  NonFuelBudgetCategory,
  VerifiedPlaceDto,
} from "../types/copilot";

const STOP_CATEGORIES: DraftStopCategory[] = [
  "Checkpoint",
  "Destination",
  "Hotel",
  "Fuel",
  "Food",
  "Break",
  "Attraction",
];

const ACCOMMODATION_TYPES: AccommodationType[] = [
  "Hotel",
  "Hostel",
  "Homestay",
  "Resort",
  "Campsite",
  "Other",
];

const NON_FUEL_CATEGORY_LABELS: Record<NonFuelBudgetCategory, string> = {
  Accommodation: "Accommodation",
  Food: "Food & Hydration",
  TollsAndPermits: "Tolls & Permits",
  Miscellaneous: "Miscellaneous",
};

interface CopilotDraftReviewProps {
  draft: ExpeditionDraftDto;
  onUpdateDraft: (
    updater: (current: ExpeditionDraftDto) => ExpeditionDraftDto
  ) => void;
  onRefine: (instruction: string) => void;
  onApprove: () => void;
  onDiscard: () => void;
  onSwitchToManual: () => void;
  isRefining: boolean;
  isApproving: boolean;
}

export function CopilotDraftReview({
  draft,
  onUpdateDraft,
  onRefine,
  onApprove,
  onDiscard,
  onSwitchToManual,
  isRefining,
  isApproving,
}: CopilotDraftReviewProps) {
  const [refineText, setRefineText] = useState("");
  const [refineError, setRefineError] = useState<string | null>(null);
  const [metadataError, setMetadataError] = useState<string | null>(null);

  const unresolvedCount = draft.stops.filter(
    (s) => s.resolutionStatus !== "Resolved" || !s.resolvedPlace?.placeId
  ).length;

  const isBusy = isRefining || isApproving;

  const recomputeResolutionSummary = (
    stops: ExpeditionDraftDto["stops"]
  ): ExpeditionDraftDto["resolutionStatus"] => {
    const resolvedStopCount = stops.filter(
      (s) => s.resolutionStatus === "Resolved"
    ).length;
    const ambiguousStopCount = stops.filter(
      (s) => s.resolutionStatus === "Ambiguous"
    ).length;
    const unresolvedStopCount = stops.filter(
      (s) => s.resolutionStatus === "Unresolved"
    ).length;

    const overall =
      resolvedStopCount === stops.length
        ? "Resolved"
        : resolvedStopCount > 0
          ? "Partial"
          : "Unresolved";

    return {
      overall,
      resolvedStopCount,
      ambiguousStopCount,
      unresolvedStopCount,
    };
  };

  const applyVerifiedPlaceToStop = (
    stopKey: string,
    place: VerifiedPlaceDto
  ) => {
    onUpdateDraft((current) => {
      const updatedStops = current.stops.map((s) =>
        s.draftStopKey === stopKey
          ? {
              ...s,
              resolutionStatus: "Resolved" as const,
              resolvedPlace: place,
              candidatePlaces: [],
            }
          : s
      );

      return {
        ...current,
        stops: updatedStops,
        resolutionStatus: recomputeResolutionSummary(updatedStops),
        warnings: current.warnings.filter((w) => w.targetKey !== stopKey),
      };
    });
  };

  const handleAutocompleteSelect = (
    stopKey: string,
    location: PlaceLocation | null
  ) => {
    if (!location || !location.placeId || !location.formattedAddress) {
      return;
    }

    if (
      location.coordinates.latitude === null ||
      location.coordinates.longitude === null
    ) {
      return;
    }

    applyVerifiedPlaceToStop(stopKey, {
      placeId: location.placeId,
      displayName: location.displayName || location.formattedAddress,
      formattedAddress: location.formattedAddress,
      latitude: location.coordinates.latitude,
      longitude: location.coordinates.longitude,
    });
  };

  const handleMoveStop = (index: number, direction: -1 | 1) => {
    const targetIndex = index + direction;
    if (targetIndex < 0 || targetIndex >= draft.stops.length) {
      return;
    }

    onUpdateDraft((current) => {
      const copy = [...current.stops];
      const [moved] = copy.splice(index, 1);
      copy.splice(targetIndex, 0, moved);
      const resequenced = copy.map((s, idx) => ({ ...s, sequence: idx + 1 }));
      return { ...current, stops: resequenced };
    });
  };

  const handleRemoveStop = (stopKey: string) => {
    if (draft.stops.length <= 1) {
      return;
    }

    onUpdateDraft((current) => {
      const remainingStops = current.stops
        .filter((s) => s.draftStopKey !== stopKey)
        .map((s, idx) => ({ ...s, sequence: idx + 1 }));

      return {
        ...current,
        stops: remainingStops,
        accommodations: current.accommodations.filter(
          (a) => a.linkedDraftStopKey !== stopKey
        ),
        resolutionStatus: recomputeResolutionSummary(remainingStops),
        warnings: current.warnings.filter((w) => w.targetKey !== stopKey),
      };
    });
  };

  const handleRefineSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const parsed = refineInstructionSchema.safeParse({
      instruction: refineText,
    });
    if (!parsed.success) {
      setRefineError(
        parsed.error.issues[0]?.message ?? "Enter a refinement instruction."
      );
      return;
    }
    setRefineError(null);
    onRefine(parsed.data.instruction);
    setRefineText("");
  };

  const handleApproveClick = () => {
    const metaCheck = draftMetadataSchema.safeParse(draft.metadata);
    if (!metaCheck.success) {
      setMetadataError(
        metaCheck.error.issues[0]?.message ?? "Invalid trip metadata."
      );
      return;
    }
    setMetadataError(null);
    onApprove();
  };

  return (
    <Stack spacing={3}>
      {/* Draft Header & Actions */}
      <Paper
        className="neo-convex"
        sx={{
          p: { xs: 2, sm: 3 },
          borderRadius: 3,
          bgcolor: "background.paper",
          border: "1px solid",
          borderColor: "divider",
        }}
      >
        <Stack
          direction={{ xs: "column", md: "row" }}
          spacing={2}
          sx={{
            justifyContent: "space-between",
            alignItems: { xs: "flex-start", md: "center" },
          }}
        >
          <Stack spacing={0.8}>
            <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap" }}>
              <Chip
                size="small"
                label={`DRAFT v${draft.revision}`}
                color="primary"
                sx={{
                  fontFamily: '"JetBrains Mono", monospace',
                  fontWeight: 800,
                  fontSize: "0.7rem",
                }}
              />
              <Chip
                size="small"
                icon={
                  unresolvedCount === 0 ? (
                    <CheckCircleIcon sx={{ fontSize: 15 }} />
                  ) : (
                    <WarningAmberIcon sx={{ fontSize: 15 }} />
                  )
                }
                color={unresolvedCount === 0 ? "success" : "warning"}
                label={
                  unresolvedCount === 0
                    ? `All ${draft.stops.length} stops verified`
                    : `${unresolvedCount} stop(s) need confirmation`
                }
                sx={{
                  fontFamily: '"JetBrains Mono", monospace',
                  fontSize: "0.7rem",
                }}
              />
              <Chip
                size="small"
                variant="outlined"
                label={`Currency: ${draft.metadata.currencyCode}`}
                sx={{
                  fontFamily: '"JetBrains Mono", monospace',
                  fontSize: "0.7rem",
                }}
              />
            </Stack>
            <Typography variant="caption" sx={{ color: "text.secondary" }}>
              Drafts are not saved until you click{" "}
              <strong>Approve &amp; Create Expedition</strong>.
            </Typography>
          </Stack>

          <Stack direction="row" spacing={1.2} sx={{ flexWrap: "wrap" }}>
            <Button
              variant="outlined"
              size="small"
              color="inherit"
              onClick={onDiscard}
              disabled={isBusy}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              Discard Draft
            </Button>
            <Button
              variant="outlined"
              size="small"
              startIcon={<EditNoteIcon />}
              onClick={onSwitchToManual}
              disabled={isBusy}
              sx={{ textTransform: "none", fontWeight: 700 }}
            >
              Switch to Manual
            </Button>
          </Stack>
        </Stack>

        {draft.warnings.length > 0 && (
          <Stack spacing={1} sx={{ mt: 2 }}>
            {draft.warnings.map((warning, idx) => (
              <Alert key={`${warning.code}-${idx}`} severity="warning">
                {warning.message}
              </Alert>
            ))}
          </Stack>
        )}
      </Paper>

      {/* Conversational Refinement Bar */}
      <Paper
        className="neo-convex"
        sx={{
          p: 2.5,
          borderRadius: 3,
          bgcolor: "background.paper",
          border: "1px solid",
          borderColor: "divider",
        }}
      >
        <form onSubmit={handleRefineSubmit}>
          <Stack spacing={1.5}>
            <Typography
              variant="subtitle2"
              sx={{
                fontFamily: '"JetBrains Mono", monospace',
                fontWeight: 800,
                textTransform: "uppercase",
                fontSize: "0.74rem",
              }}
            >
              Conversational Refinement (Optional)
            </Typography>
            <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
              <TextField
                size="small"
                fullWidth
                placeholder='e.g. "Make Day 2 shorter", "Swap night 3 stay for a campsite", "Add a scenic overlook"'
                value={refineText}
                onChange={(e) => {
                  setRefineText(e.target.value);
                  if (refineError) setRefineError(null);
                }}
                error={Boolean(refineError)}
                helperText={refineError ?? undefined}
                disabled={isBusy}
              />
              <Button
                type="submit"
                variant="outlined"
                startIcon={<AutoAwesomeIcon />}
                disabled={isBusy}
                sx={{
                  whiteSpace: "nowrap",
                  textTransform: "none",
                  fontWeight: 700,
                }}
              >
                {isRefining ? "Refining..." : "Refine Draft"}
              </Button>
            </Stack>
          </Stack>
        </form>
      </Paper>

      {/* Editable Trip Metadata */}
      <Paper
        className="neo-convex"
        sx={{
          p: 2.5,
          borderRadius: 3,
          bgcolor: "background.paper",
          border: "1px solid",
          borderColor: "divider",
        }}
      >
        <Typography
          variant="h6"
          sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800, mb: 2 }}
        >
          Expedition Overview
        </Typography>

        {metadataError && (
          <Alert severity="error" sx={{ mb: 2 }}>
            {metadataError}
          </Alert>
        )}

        <Grid container spacing={2}>
          <Grid size={{ xs: 12, md: 6 }}>
            <TextField
              label="Expedition Title"
              fullWidth
              size="small"
              value={draft.metadata.name}
              onChange={(e) =>
                onUpdateDraft((c) => ({
                  ...c,
                  metadata: { ...c.metadata, name: e.target.value },
                }))
              }
              disabled={isBusy}
            />
          </Grid>
          <Grid size={{ xs: 6, md: 3 }}>
            <TextField
              label="Start Date"
              type="date"
              fullWidth
              size="small"
              value={draft.metadata.startDate}
              onChange={(e) =>
                onUpdateDraft((c) => ({
                  ...c,
                  metadata: { ...c.metadata, startDate: e.target.value },
                }))
              }
              slotProps={{ inputLabel: { shrink: true } }}
              disabled={isBusy}
            />
          </Grid>
          <Grid size={{ xs: 6, md: 3 }}>
            <TextField
              label="End Date"
              type="date"
              fullWidth
              size="small"
              value={draft.metadata.endDate}
              onChange={(e) =>
                onUpdateDraft((c) => ({
                  ...c,
                  metadata: { ...c.metadata, endDate: e.target.value },
                }))
              }
              slotProps={{ inputLabel: { shrink: true } }}
              disabled={isBusy}
            />
          </Grid>
          <Grid size={{ xs: 12 }}>
            <TextField
              label="Description"
              fullWidth
              multiline
              rows={2}
              size="small"
              value={draft.metadata.description ?? ""}
              onChange={(e) =>
                onUpdateDraft((c) => ({
                  ...c,
                  metadata: {
                    ...c.metadata,
                    description: e.target.value || null,
                  },
                }))
              }
              disabled={isBusy}
            />
          </Grid>
        </Grid>
      </Paper>

      {/* Itinerary Stops Editor & Google Places Confirmation */}
      <Paper
        className="neo-convex"
        sx={{
          p: 2.5,
          borderRadius: 3,
          bgcolor: "background.paper",
          border: "1px solid",
          borderColor: "divider",
        }}
      >
        <Stack
          direction="row"
          sx={{ justifyContent: "space-between", alignItems: "center", mb: 2 }}
        >
          <Typography
            variant="h6"
            sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800 }}
          >
            Itinerary Stops ({draft.stops.length})
          </Typography>
          <Typography variant="caption" sx={{ color: "text.secondary" }}>
            Server-verified Google Places locations
          </Typography>
        </Stack>

        <Stack spacing={2}>
          {draft.stops.map((stop, idx) => {
            const isVerified =
              stop.resolutionStatus === "Resolved" &&
              Boolean(stop.resolvedPlace?.placeId);

            return (
              <Box
                key={stop.draftStopKey}
                className="neo-inset"
                sx={{
                  p: 2,
                  borderRadius: 2,
                  border: "1px solid",
                  borderColor: isVerified ? "divider" : "warning.main",
                }}
              >
                <Stack spacing={1.5}>
                  <Stack
                    direction="row"
                    sx={{
                      justifyContent: "space-between",
                      alignItems: "center",
                    }}
                  >
                    <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                      <Chip
                        size="small"
                        label={`#${stop.sequence} • Day ${stop.dayNumber}`}
                        sx={{
                          fontFamily: '"JetBrains Mono", monospace',
                          fontWeight: 700,
                          fontSize: "0.7rem",
                        }}
                      />
                      <Chip
                        size="small"
                        color={isVerified ? "success" : "warning"}
                        label={stop.resolutionStatus}
                        sx={{
                          fontFamily: '"JetBrains Mono", monospace',
                          fontSize: "0.68rem",
                        }}
                      />
                    </Stack>

                    <Stack direction="row" spacing={0.5}>
                      <Tooltip title="Move Up">
                        <span>
                          <IconButton
                            size="small"
                            disabled={idx === 0 || isBusy}
                            onClick={() => handleMoveStop(idx, -1)}
                          >
                            <ArrowUpwardIcon fontSize="small" />
                          </IconButton>
                        </span>
                      </Tooltip>
                      <Tooltip title="Move Down">
                        <span>
                          <IconButton
                            size="small"
                            disabled={idx === draft.stops.length - 1 || isBusy}
                            onClick={() => handleMoveStop(idx, 1)}
                          >
                            <ArrowDownwardIcon fontSize="small" />
                          </IconButton>
                        </span>
                      </Tooltip>
                      <Tooltip title="Remove Stop">
                        <span>
                          <IconButton
                            size="small"
                            color="error"
                            disabled={draft.stops.length <= 1 || isBusy}
                            onClick={() => handleRemoveStop(stop.draftStopKey)}
                          >
                            <DeleteIcon fontSize="small" />
                          </IconButton>
                        </span>
                      </Tooltip>
                    </Stack>
                  </Stack>

                  <Grid container spacing={1.5}>
                    <Grid size={{ xs: 12, sm: 4 }}>
                      <TextField
                        label="Stop Name"
                        size="small"
                        fullWidth
                        value={stop.name}
                        onChange={(e) =>
                          onUpdateDraft((c) => ({
                            ...c,
                            stops: c.stops.map((s) =>
                              s.draftStopKey === stop.draftStopKey
                                ? { ...s, name: e.target.value }
                                : s
                            ),
                          }))
                        }
                        disabled={isBusy}
                      />
                    </Grid>
                    <Grid size={{ xs: 12, sm: 3 }}>
                      <TextField
                        select
                        label="Category"
                        size="small"
                        fullWidth
                        value={stop.category}
                        onChange={(e) =>
                          onUpdateDraft((c) => ({
                            ...c,
                            stops: c.stops.map((s) =>
                              s.draftStopKey === stop.draftStopKey
                                ? {
                                    ...s,
                                    category: e.target.value as DraftStopCategory,
                                  }
                                : s
                            ),
                          }))
                        }
                        disabled={isBusy}
                      >
                        {STOP_CATEGORIES.map((cat) => (
                          <MenuItem key={cat} value={cat}>
                            {cat}
                          </MenuItem>
                        ))}
                      </TextField>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 2.5 }}>
                      <TextField
                        label="Arrival"
                        type="date"
                        size="small"
                        fullWidth
                        value={stop.arrivalDate}
                        onChange={(e) =>
                          onUpdateDraft((c) => ({
                            ...c,
                            stops: c.stops.map((s) =>
                              s.draftStopKey === stop.draftStopKey
                                ? { ...s, arrivalDate: e.target.value }
                                : s
                            ),
                          }))
                        }
                        slotProps={{ inputLabel: { shrink: true } }}
                        disabled={isBusy}
                      />
                    </Grid>
                    <Grid size={{ xs: 6, sm: 2.5 }}>
                      <TextField
                        label="Departure"
                        type="date"
                        size="small"
                        fullWidth
                        value={stop.departureDate}
                        onChange={(e) =>
                          onUpdateDraft((c) => ({
                            ...c,
                            stops: c.stops.map((s) =>
                              s.draftStopKey === stop.draftStopKey
                                ? { ...s, departureDate: e.target.value }
                                : s
                            ),
                          }))
                        }
                        slotProps={{ inputLabel: { shrink: true } }}
                        disabled={isBusy}
                      />
                    </Grid>
                  </Grid>

                  {isVerified && stop.resolvedPlace ? (
                    <Typography
                      variant="caption"
                      className="font-mono"
                      sx={{ color: "text.secondary" }}
                    >
                      Verified Place: {stop.resolvedPlace.formattedAddress} (
                      {stop.resolvedPlace.latitude.toFixed(4)},{" "}
                      {stop.resolvedPlace.longitude.toFixed(4)})
                    </Typography>
                  ) : null}

                  {/* Candidate chips for Ambiguous stops */}
                  {stop.resolutionStatus === "Ambiguous" &&
                    stop.candidatePlaces.length > 0 && (
                      <Stack spacing={1}>
                        <Typography variant="caption" color="warning.main">
                          Select the matching location:
                        </Typography>
                        <Stack
                          direction="row"
                          spacing={1}
                          sx={{ flexWrap: "wrap", gap: 1 }}
                        >
                          {stop.candidatePlaces.map((candidate) => (
                            <Chip
                              key={candidate.placeId}
                              clickable
                              color="primary"
                              variant="outlined"
                              label={`${candidate.displayName} — ${candidate.formattedAddress}`}
                              onClick={() =>
                                applyVerifiedPlaceToStop(
                                  stop.draftStopKey,
                                  candidate
                                )
                              }
                            />
                          ))}
                        </Stack>
                      </Stack>
                    )}

                  {/* PlaceAutocomplete override or manual resolution */}
                  <PlaceAutocomplete
                    label={
                      isVerified
                        ? "Change Verified Google Place (Optional)"
                        : "Search & Select Verified Google Place (Required)"
                    }
                    value={
                      stop.resolvedPlace
                        ? {
                            placeId: stop.resolvedPlace.placeId,
                            displayName: stop.resolvedPlace.displayName,
                            formattedAddress:
                              stop.resolvedPlace.formattedAddress,
                            coordinates: {
                              latitude: stop.resolvedPlace.latitude,
                              longitude: stop.resolvedPlace.longitude,
                            },
                          }
                        : null
                    }
                    onPlaceSelected={(place) =>
                      handleAutocompleteSelect(stop.draftStopKey, place)
                    }
                    disabled={isBusy}
                  />

                  <TextField
                    label="Notes"
                    size="small"
                    fullWidth
                    value={stop.notes ?? ""}
                    onChange={(e) =>
                      onUpdateDraft((c) => ({
                        ...c,
                        stops: c.stops.map((s) =>
                          s.draftStopKey === stop.draftStopKey
                            ? { ...s, notes: e.target.value || null }
                            : s
                        ),
                      }))
                    }
                    disabled={isBusy}
                  />
                </Stack>
              </Box>
            );
          })}
        </Stack>
      </Paper>

      {/* Accommodations & Budget Split */}
      <Grid container spacing={3}>
        <Grid size={{ xs: 12, lg: 6 }}>
          <Paper
            className="neo-convex"
            sx={{
              p: 2.5,
              borderRadius: 3,
              bgcolor: "background.paper",
              border: "1px solid",
              borderColor: "divider",
              height: "100%",
            }}
          >
            <Stack
              direction="row"
              spacing={1}
              sx={{ alignItems: "center", mb: 2 }}
            >
              <HotelIcon color="primary" />
              <Typography
                variant="h6"
                sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800 }}
              >
                Suggested Lodging ({draft.accommodations.length})
              </Typography>
            </Stack>

            {draft.accommodations.length === 0 ? (
              <Typography variant="body2" sx={{ color: "text.secondary" }}>
                No overnight stays included in this draft.
              </Typography>
            ) : (
              <Stack spacing={2}>
                {draft.accommodations.map((acc) => (
                  <Box
                    key={acc.draftAccommodationKey}
                    className="neo-inset"
                    sx={{
                      p: 1.5,
                      borderRadius: 2,
                      border: "1px solid",
                      borderColor: "divider",
                    }}
                  >
                    <Grid container spacing={1.5}>
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <TextField
                          label="Stay Name"
                          size="small"
                          fullWidth
                          value={acc.name}
                          onChange={(e) =>
                            onUpdateDraft((c) => ({
                              ...c,
                              accommodations: c.accommodations.map((a) =>
                                a.draftAccommodationKey ===
                                acc.draftAccommodationKey
                                  ? { ...a, name: e.target.value }
                                  : a
                              ),
                            }))
                          }
                          disabled={isBusy}
                        />
                      </Grid>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <TextField
                          select
                          label="Type"
                          size="small"
                          fullWidth
                          value={acc.type}
                          onChange={(e) =>
                            onUpdateDraft((c) => ({
                              ...c,
                              accommodations: c.accommodations.map((a) =>
                                a.draftAccommodationKey ===
                                acc.draftAccommodationKey
                                  ? {
                                      ...a,
                                      type: e.target.value as AccommodationType,
                                    }
                                  : a
                              ),
                            }))
                          }
                          disabled={isBusy}
                        >
                          {ACCOMMODATION_TYPES.map((t) => (
                            <MenuItem key={t} value={t}>
                              {t}
                            </MenuItem>
                          ))}
                        </TextField>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <TextField
                          label={`Cost (${draft.metadata.currencyCode})`}
                          type="number"
                          size="small"
                          fullWidth
                          value={acc.estimatedCost}
                          onChange={(e) =>
                            onUpdateDraft((c) => ({
                              ...c,
                              accommodations: c.accommodations.map((a) =>
                                a.draftAccommodationKey ===
                                acc.draftAccommodationKey
                                  ? {
                                      ...a,
                                      estimatedCost: Math.max(
                                        0,
                                        Number(e.target.value) || 0
                                      ),
                                    }
                                  : a
                              ),
                            }))
                          }
                          disabled={isBusy}
                        />
                      </Grid>
                    </Grid>
                  </Box>
                ))}
              </Stack>
            )}
          </Paper>
        </Grid>

        {/* Budget & RidePlanner-Owned Deterministic Fuel */}
        <Grid size={{ xs: 12, lg: 6 }}>
          <Paper
            className="neo-convex"
            sx={{
              p: 2.5,
              borderRadius: 3,
              bgcolor: "background.paper",
              border: "1px solid",
              borderColor: "divider",
              height: "100%",
            }}
          >
            <Stack spacing={2}>
              <Stack
                direction="row"
                spacing={1}
                sx={{ alignItems: "center", justifyContent: "space-between" }}
              >
                <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                  <LocalGasStationIcon color="info" />
                  <Typography
                    variant="h6"
                    sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800 }}
                  >
                    Fuel (RidePlanner-Owned) &amp; Budget
                  </Typography>
                </Stack>
                <Chip
                  size="small"
                  color={
                    draft.fuelContext.status === "Computed"
                      ? "success"
                      : "default"
                  }
                  label={
                    draft.fuelContext.status === "Computed"
                      ? "Deterministic Fuel Ready"
                      : draft.fuelContext.status === "PendingVehicleProfile"
                        ? "Pending Mileage / Fuel Price"
                        : "Pending Authoritative Route"
                  }
                />
              </Stack>

              <Alert severity="info">
                {draft.fuelContext.status === "Computed"
                  ? `Authoritative route: ${draft.fuelContext.authoritativeRouteDistanceKm} km • Est. fuel: ${draft.fuelContext.estimatedFuelLitres} L (${draft.metadata.currencyCode} ${draft.fuelContext.estimatedFuelCost}). Recomputed server-side from verified stops on approval.`
                  : draft.fuelContext.notes ??
                    "Fuel remains pending until authoritative route distance, mileage, and fuel price are available."}
              </Alert>

              <Grid container spacing={1.5}>
                <Grid size={{ xs: 12, sm: 4 }}>
                  <TextField
                    label={`Target Budget (${draft.metadata.currencyCode})`}
                    type="number"
                    size="small"
                    fullWidth
                    value={draft.budgetAllocations.targetBudget ?? ""}
                    onChange={(e) =>
                      onUpdateDraft((c) => ({
                        ...c,
                        budgetAllocations: {
                          ...c.budgetAllocations,
                          targetBudget:
                            e.target.value === ""
                              ? null
                              : Math.max(0, Number(e.target.value) || 0),
                        },
                      }))
                    }
                    disabled={isBusy}
                  />
                </Grid>
                <Grid size={{ xs: 6, sm: 4 }}>
                  <TextField
                    label="Mileage (km/L)"
                    type="number"
                    size="small"
                    fullWidth
                    value={draft.fuelContext.vehicleMileageKmPerLitre ?? ""}
                    onChange={(e) =>
                      onUpdateDraft((c) => ({
                        ...c,
                        fuelContext: {
                          ...c.fuelContext,
                          vehicleMileageKmPerLitre:
                            e.target.value === ""
                              ? null
                              : Math.max(0, Number(e.target.value) || 0),
                        },
                      }))
                    }
                    disabled={isBusy}
                  />
                </Grid>
                <Grid size={{ xs: 6, sm: 4 }}>
                  <TextField
                    label={`Fuel Price (${draft.metadata.currencyCode}/L)`}
                    type="number"
                    size="small"
                    fullWidth
                    value={draft.fuelContext.fuelPricePerLitre ?? ""}
                    onChange={(e) =>
                      onUpdateDraft((c) => ({
                        ...c,
                        fuelContext: {
                          ...c.fuelContext,
                          fuelPricePerLitre:
                            e.target.value === ""
                              ? null
                              : Math.max(0, Number(e.target.value) || 0),
                        },
                      }))
                    }
                    disabled={isBusy}
                  />
                </Grid>
              </Grid>

              <Divider />

              <Typography
                variant="subtitle2"
                sx={{
                  fontFamily: '"JetBrains Mono", monospace',
                  fontSize: "0.72rem",
                  fontWeight: 700,
                }}
              >
                AI-Suggested Non-Fuel Allocations
              </Typography>

              <Stack spacing={1}>
                {draft.budgetAllocations.nonFuelEstimates.map((est, idx) => (
                  <Stack
                    key={`${est.category}-${idx}`}
                    direction="row"
                    spacing={1.5}
                    sx={{ alignItems: "center" }}
                  >
                    <Typography variant="body2" sx={{ flex: 1 }}>
                      <strong>{NON_FUEL_CATEGORY_LABELS[est.category]}:</strong>{" "}
                      {est.name}
                    </Typography>
                    <TextField
                      type="number"
                      size="small"
                      sx={{ width: 130 }}
                      value={est.estimatedAmount}
                      onChange={(e) =>
                        onUpdateDraft((c) => ({
                          ...c,
                          budgetAllocations: {
                            ...c.budgetAllocations,
                            nonFuelEstimates:
                              c.budgetAllocations.nonFuelEstimates.map(
                                (item, i) =>
                                  i === idx
                                    ? {
                                        ...item,
                                        estimatedAmount: Math.max(
                                          0,
                                          Number(e.target.value) || 0
                                        ),
                                      }
                                    : item
                              ),
                          },
                        }))
                      }
                      disabled={isBusy}
                    />
                  </Stack>
                ))}
              </Stack>
            </Stack>
          </Paper>
        </Grid>
      </Grid>

      {/* Checklist Preview */}
      {draft.checklist.categories.length > 0 && (
        <Paper
          className="neo-convex"
          sx={{
            p: 2.5,
            borderRadius: 3,
            bgcolor: "background.paper",
            border: "1px solid",
            borderColor: "divider",
          }}
        >
          <Typography
            variant="h6"
            sx={{ fontFamily: '"Outfit", sans-serif', fontWeight: 800, mb: 1.5 }}
          >
            Suggested Preparation Checklist
          </Typography>
          <Grid container spacing={2}>
            {draft.checklist.categories.map((cat) => (
              <Grid key={cat.name} size={{ xs: 12, sm: 6, md: 4 }}>
                <Box
                  className="neo-inset"
                  sx={{
                    p: 1.5,
                    borderRadius: 2,
                    border: "1px solid",
                    borderColor: "divider",
                  }}
                >
                  <Typography variant="subtitle2" sx={{ fontWeight: 800, mb: 1 }}>
                    {cat.name}
                  </Typography>
                  <Stack spacing={0.5}>
                    {cat.items.map((item) => (
                      <Typography
                        key={item.title}
                        variant="caption"
                        sx={{ color: "text.secondary" }}
                      >
                        • {item.title} {item.isRequired ? "(Required)" : ""}
                      </Typography>
                    ))}
                  </Stack>
                </Box>
              </Grid>
            ))}
          </Grid>
        </Paper>
      )}

      {/* Explicit Approval Action Bar */}
      <Paper
        className="neo-convex"
        sx={{
          p: 2.5,
          borderRadius: 3,
          bgcolor: "background.paper",
          border: "1px solid",
          borderColor: "primary.main",
        }}
      >
        <Stack
          direction={{ xs: "column", sm: "row" }}
          spacing={2}
          sx={{ justifyContent: "space-between", alignItems: "center" }}
        >
          <Box>
            <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
              Ready to Save This Expedition?
            </Typography>
            <Typography variant="caption" sx={{ color: "text.secondary" }}>
              {unresolvedCount > 0
                ? `Confirm ${unresolvedCount} remaining stop location(s) above before approving.`
                : "RidePlanner will verify all places server-side, compute deterministic route/fuel, and create your expedition."}
            </Typography>
          </Box>

          <Button
            variant="contained"
            size="large"
            onClick={handleApproveClick}
            disabled={isBusy || unresolvedCount > 0}
            className="glow-indigo"
            sx={{
              bgcolor: "#6366f1",
              color: "#ffffff",
              fontFamily: '"JetBrains Mono", monospace',
              fontWeight: 800,
              fontSize: "0.82rem",
              px: 3.5,
              py: 1.2,
              "&:hover": { bgcolor: "#4f46e5" },
            }}
          >
            {isApproving
              ? "Creating Expedition..."
              : "Approve & Create Expedition"}
          </Button>
        </Stack>
      </Paper>
    </Stack>
  );
}
