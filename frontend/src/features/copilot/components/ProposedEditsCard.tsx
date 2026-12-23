import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import {
  Box,
  Button,
  Checkbox,
  Chip,
  Divider,
  Stack,
  Typography,
} from "@mui/material";
import { useState } from "react";

import { PlaceAutocomplete } from "@/shared/maps";
import type { PlaceLocation } from "@/shared/maps/types/place";

import type { ProposedTripEditsDto, VerifiedPlaceDto } from "../types/copilot";

interface ProposedEditsCardProps {
  messageId: string;
  proposedEdits: ProposedTripEditsDto;
  editsApplied: boolean;
  isApplyingEdits: boolean;
  isSending: boolean;
  onApprove?: (messageId: string, edits: ProposedTripEditsDto) => void;
  onDismiss?: (messageId: string) => void;
  onResolveStop?: (
    messageId: string,
    stopKey: string,
    place: VerifiedPlaceDto
  ) => void;
}

export function ProposedEditsCard({
  messageId,
  proposedEdits,
  editsApplied,
  isApplyingEdits,
  isSending,
  onApprove,
  onDismiss,
  onResolveStop,
}: ProposedEditsCardProps) {
  const [includeMetadata, setIncludeMetadata] = useState(true);
  const [includeReorder, setIncludeReorder] = useState(true);
  const [stopSelection, setStopSelection] = useState<Record<string, boolean>>(
    {}
  );
  const [budgetSelection, setBudgetSelection] = useState<
    Record<number, boolean>
  >({});
  const [checklistSelection, setChecklistSelection] = useState<
    Record<number, boolean>
  >({});

  const hasMetadata = Boolean(proposedEdits.metadataUpdate);
  const stops = proposedEdits.stopsToAdd ?? [];
  const reorderedStops = proposedEdits.reorderedStops ?? [];
  const budgets = proposedEdits.nonFuelEstimatesToAdd ?? [];
  const checklist = proposedEdits.checklistItemsToAdd ?? [];

  const isStopSelected = (key: string) => stopSelection[key] !== false;
  const isBudgetSelected = (idx: number) => budgetSelection[idx] !== false;
  const isChecklistSelected = (idx: number) =>
    checklistSelection[idx] !== false;

  const selectedStops = stops.filter((s) => isStopSelected(s.draftStopKey));
  const selectedBudgets = budgets.filter((_, idx) => isBudgetSelected(idx));
  const selectedChecklist = checklist.filter((_, idx) =>
    isChecklistSelected(idx)
  );
  const metadataSelected = hasMetadata && includeMetadata;
  const reorderSelected = reorderedStops.length > 0 && includeReorder;

  const totalItems =
    (hasMetadata ? 1 : 0) +
    stops.length +
    (reorderedStops.length > 0 ? 1 : 0) +
    budgets.length +
    checklist.length;

  const selectedCount =
    (metadataSelected ? 1 : 0) +
    selectedStops.length +
    (reorderSelected ? 1 : 0) +
    selectedBudgets.length +
    selectedChecklist.length;

  const hasUnresolvedSelectedStop = selectedStops.some(
    (s) => s.resolutionStatus !== "Resolved"
  );

  const handleManualPlacePick = (
    stopKey: string,
    location: PlaceLocation | null
  ) => {
    if (
      !location ||
      !location.placeId ||
      location.coordinates.latitude === null ||
      location.coordinates.longitude === null ||
      !onResolveStop
    ) {
      return;
    }

    onResolveStop(messageId, stopKey, {
      placeId: location.placeId,
      displayName: location.displayName || location.formattedAddress,
      formattedAddress: location.formattedAddress,
      latitude: location.coordinates.latitude,
      longitude: location.coordinates.longitude,
    });
  };

  const handleApproveClick = () => {
    if (!onApprove || selectedCount === 0) {
      return;
    }

    const filteredEdits: ProposedTripEditsDto = {
      tripId: proposedEdits.tripId,
      summary: proposedEdits.summary,
      metadataUpdate: metadataSelected ? proposedEdits.metadataUpdate : null,
      stopsToAdd: selectedStops.length > 0 ? selectedStops : null,
      reorderedStops: reorderSelected ? reorderedStops : null,
      nonFuelEstimatesToAdd:
        selectedBudgets.length > 0 ? selectedBudgets : null,
      checklistItemsToAdd:
        selectedChecklist.length > 0 ? selectedChecklist : null,
    };

    onApprove(messageId, filteredEdits);
  };

  const approveLabel = isApplyingEdits
    ? "Applying..."
    : selectedCount === totalItems
      ? "Approve & Apply Edits"
      : `Apply Selected (${selectedCount} of ${totalItems})`;

  return (
    <Box
      className="neo-inset"
      sx={{
        mt: 1.5,
        p: 1.5,
        borderRadius: 2,
        border: "1px solid",
        borderColor: editsApplied ? "success.main" : "primary.main",
        bgcolor: "background.default",
      }}
    >
      <Stack spacing={1.25}>
        <Stack
          direction="row"
          spacing={1}
          sx={{ justifyContent: "space-between", alignItems: "center" }}
        >
          <Typography
            variant="caption"
            sx={{
              fontFamily: '"JetBrains Mono", monospace',
              fontWeight: 800,
              color: editsApplied ? "success.main" : "primary.light",
            }}
          >
            {editsApplied ? "APPLIED TO EXPEDITION" : "PROPOSED TRIP UPDATES"}
          </Typography>
          {editsApplied ? (
            <CheckCircleIcon color="success" sx={{ fontSize: 16 }} />
          ) : (
            totalItems > 1 && (
              <Typography
                variant="caption"
                sx={{ color: "text.secondary", fontSize: "0.68rem" }}
              >
                {selectedCount}/{totalItems} selected
              </Typography>
            )
          )}
        </Stack>

        <Typography variant="caption" sx={{ color: "text.secondary" }}>
          {proposedEdits.summary}
        </Typography>

        <Divider />

        {hasMetadata && proposedEdits.metadataUpdate && (
          <Stack
            direction="row"
            spacing={0.5}
            sx={{
              alignItems: "flex-start",
              opacity: editsApplied || metadataSelected ? 1 : 0.55,
            }}
          >
            {!editsApplied && (
              <Checkbox
                size="small"
                checked={includeMetadata}
                onChange={(e) => setIncludeMetadata(e.target.checked)}
                slotProps={{
                  input: { "aria-label": "Include trip metadata update" },
                }}
                sx={{ p: 0.25, mt: -0.25 }}
              />
            )}
            <Stack spacing={0.25}>
              <Typography variant="caption" sx={{ fontWeight: 700 }}>
                Trip Metadata:
              </Typography>
              {proposedEdits.metadataUpdate.updatedName && (
                <Typography variant="caption">
                  • Name → {proposedEdits.metadataUpdate.updatedName}
                </Typography>
              )}
              {(proposedEdits.metadataUpdate.updatedStartDate ||
                proposedEdits.metadataUpdate.updatedEndDate) && (
                <Typography variant="caption">
                  • Dates →{" "}
                  {proposedEdits.metadataUpdate.updatedStartDate ??
                    "(unchanged)"}{" "}
                  to{" "}
                  {proposedEdits.metadataUpdate.updatedEndDate ?? "(unchanged)"}
                </Typography>
              )}
              {proposedEdits.metadataUpdate.updatedDescription && (
                <Typography variant="caption">
                  • Description updated
                </Typography>
              )}
            </Stack>
          </Stack>
        )}

        {stops.length > 0 && (
          <Stack spacing={0.75}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Stops to Add ({stops.length}):
            </Typography>
            {stops.map((stop) => {
              const checked = isStopSelected(stop.draftStopKey);
              return (
                <Box
                  key={stop.draftStopKey}
                  sx={{
                    p: 1,
                    borderRadius: 1.5,
                    border: "1px solid",
                    borderColor:
                      !editsApplied && !checked
                        ? "divider"
                        : stop.resolutionStatus === "Resolved"
                          ? "success.main"
                          : "warning.main",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={0.5}
                    sx={{
                      alignItems: "center",
                      justifyContent: "space-between",
                    }}
                  >
                    <Stack
                      direction="row"
                      spacing={0.5}
                      sx={{ alignItems: "center", minWidth: 0 }}
                    >
                      {!editsApplied && (
                        <Checkbox
                          size="small"
                          checked={checked}
                          onChange={(e) =>
                            setStopSelection((prev) => ({
                              ...prev,
                              [stop.draftStopKey]: e.target.checked,
                            }))
                          }
                          slotProps={{
                            input: {
                              "aria-label": `Include stop ${stop.name}`,
                            },
                          }}
                          sx={{ p: 0.25 }}
                        />
                      )}
                      <Typography variant="caption" sx={{ fontWeight: 700 }}>
                        Day {stop.dayNumber}: {stop.name} ({stop.category})
                        {stop.insertAfterDisplayOrder !== null &&
                          stop.insertAfterDisplayOrder !== undefined && (
                            <Box
                              component="span"
                              sx={{
                                ml: 0.75,
                                color: "primary.light",
                                fontWeight: 600,
                              }}
                            >
                              •{" "}
                              {stop.insertAfterDisplayOrder === 0
                                ? "Insert at start"
                                : `After Stop #${stop.insertAfterDisplayOrder}`}
                            </Box>
                          )}
                      </Typography>
                    </Stack>
                    <Chip
                      size="small"
                      icon={
                        stop.resolutionStatus === "Resolved" ? (
                          <CheckCircleIcon />
                        ) : (
                          <WarningAmberIcon />
                        )
                      }
                      color={
                        stop.resolutionStatus === "Resolved"
                          ? "success"
                          : "warning"
                      }
                      label={stop.resolutionStatus}
                      sx={{ height: 20, fontSize: "0.66rem" }}
                    />
                  </Stack>

                  {stop.resolvedPlace && (
                    <Typography
                      variant="caption"
                      sx={{
                        color: "text.secondary",
                        display: "block",
                        mt: 0.25,
                      }}
                    >
                      {stop.resolvedPlace.formattedAddress}
                    </Typography>
                  )}

                  {!editsApplied &&
                    checked &&
                    stop.resolutionStatus !== "Resolved" && (
                      <Stack spacing={0.75} sx={{ mt: 0.75 }}>
                        {stop.candidatePlaces.length > 0 && (
                          <Stack
                            direction="row"
                            spacing={0.5}
                            sx={{ flexWrap: "wrap", gap: 0.5 }}
                          >
                            {stop.candidatePlaces.map((candidate) => (
                              <Chip
                                key={candidate.placeId}
                                size="small"
                                clickable
                                color="warning"
                                variant="outlined"
                                label={candidate.displayName}
                                onClick={() =>
                                  onResolveStop?.(
                                    messageId,
                                    stop.draftStopKey,
                                    candidate
                                  )
                                }
                              />
                            ))}
                          </Stack>
                        )}
                        <PlaceAutocomplete
                          value={null}
                          label={`Verify location for ${stop.name}`}
                          placeholder={`Search Google Places for "${stop.searchQuery}"...`}
                          onPlaceSelected={(loc) =>
                            handleManualPlacePick(stop.draftStopKey, loc)
                          }
                        />
                      </Stack>
                    )}
                </Box>
              );
            })}
          </Stack>
        )}

        {reorderedStops.length > 0 && (
          <Stack
            direction="row"
            spacing={0.5}
            sx={{
              alignItems: "flex-start",
              opacity: editsApplied || reorderSelected ? 1 : 0.55,
            }}
          >
            {!editsApplied && (
              <Checkbox
                size="small"
                checked={includeReorder}
                onChange={(e) => setIncludeReorder(e.target.checked)}
                slotProps={{
                  input: { "aria-label": "Include proposed stop order" },
                }}
                sx={{ p: 0.25, mt: -0.25 }}
              />
            )}
            <Stack spacing={0.25}>
              <Typography variant="caption" sx={{ fontWeight: 700 }}>
                Proposed Stop Order:
              </Typography>
              {reorderedStops
                .slice()
                .sort((a, b) => a.newDisplayOrder - b.newDisplayOrder)
                .map((item) => (
                  <Typography key={item.stopId} variant="caption">
                    • #{item.newDisplayOrder} {item.name}
                  </Typography>
                ))}
            </Stack>
          </Stack>
        )}

        {budgets.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Non-Fuel Budget Estimates:
            </Typography>
            {budgets.map((est, idx) => {
              const checked = isBudgetSelected(idx);
              return (
                <Stack
                  key={`${est.category}-${idx}`}
                  direction="row"
                  spacing={0.5}
                  sx={{
                    alignItems: "center",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  {!editsApplied && (
                    <Checkbox
                      size="small"
                      checked={checked}
                      onChange={(e) =>
                        setBudgetSelection((prev) => ({
                          ...prev,
                          [idx]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Include budget estimate ${est.name}`,
                        },
                      }}
                      sx={{ p: 0.25 }}
                    />
                  )}
                  <Typography variant="caption">
                    [{est.category}] {est.name}: {est.estimatedAmount}
                  </Typography>
                </Stack>
              );
            })}
          </Stack>
        )}

        {checklist.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Checklist Items ({checklist.length}):
            </Typography>
            {checklist.map((item, idx) => {
              const checked = isChecklistSelected(idx);
              return (
                <Stack
                  key={`${item.categoryName}-${idx}`}
                  direction="row"
                  spacing={0.5}
                  sx={{
                    alignItems: "center",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  {!editsApplied && (
                    <Checkbox
                      size="small"
                      checked={checked}
                      onChange={(e) =>
                        setChecklistSelection((prev) => ({
                          ...prev,
                          [idx]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Include checklist item ${item.title}`,
                        },
                      }}
                      sx={{ p: 0.25 }}
                    />
                  )}
                  <Typography variant="caption">
                    {item.categoryName}: {item.title}{" "}
                    {item.isRequired ? "(Required)" : ""}
                  </Typography>
                </Stack>
              );
            })}
          </Stack>
        )}

        {!editsApplied && (
          <Stack direction="row" spacing={1} sx={{ pt: 0.5 }}>
            <Button
              size="small"
              variant="contained"
              color="success"
              disabled={
                isApplyingEdits ||
                isSending ||
                selectedCount === 0 ||
                hasUnresolvedSelectedStop
              }
              onClick={handleApproveClick}
              sx={{
                textTransform: "none",
                fontWeight: 700,
                fontSize: "0.75rem",
              }}
            >
              {approveLabel}
            </Button>
            <Button
              size="small"
              variant="text"
              color="inherit"
              disabled={isApplyingEdits}
              onClick={() => onDismiss?.(messageId)}
              sx={{
                textTransform: "none",
                fontSize: "0.75rem",
              }}
            >
              Dismiss
            </Button>
          </Stack>
        )}
      </Stack>
    </Box>
  );
}
