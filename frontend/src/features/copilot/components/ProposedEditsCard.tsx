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
  const [stopAddSelection, setStopAddSelection] = useState<
    Record<string, boolean>
  >({});
  const [stopUpdateSelection, setStopUpdateSelection] = useState<
    Record<string, boolean>
  >({});
  const [stopRemoveSelection, setStopRemoveSelection] = useState<
    Record<string, boolean>
  >({});
  const [budgetAddSelection, setBudgetAddSelection] = useState<
    Record<number, boolean>
  >({});
  const [budgetUpdateSelection, setBudgetUpdateSelection] = useState<
    Record<string, boolean>
  >({});
  const [budgetRemoveSelection, setBudgetRemoveSelection] = useState<
    Record<string, boolean>
  >({});
  const [checklistAddSelection, setChecklistAddSelection] = useState<
    Record<number, boolean>
  >({});
  const [checklistRemoveSelection, setChecklistRemoveSelection] = useState<
    Record<string, boolean>
  >({});
  const [accommodationAddSelection, setAccommodationAddSelection] = useState<
    Record<number, boolean>
  >({});

  const hasMetadata = Boolean(proposedEdits.metadataUpdate);
  const stopsToAdd = proposedEdits.stopsToAdd ?? [];
  const stopsToUpdate = proposedEdits.stopsToUpdate ?? [];
  const stopsToRemove = proposedEdits.stopsToRemove ?? [];
  const reorderedStops = proposedEdits.reorderedStops ?? [];
  const budgetsToAdd = proposedEdits.nonFuelEstimatesToAdd ?? [];
  const budgetsToUpdate = proposedEdits.budgetEstimatesToUpdate ?? [];
  const budgetsToRemove = proposedEdits.budgetEstimatesToRemove ?? [];
  const checklistToAdd = proposedEdits.checklistItemsToAdd ?? [];
  const checklistToRemove = proposedEdits.checklistItemsToRemove ?? [];
  const accommodationsToAdd = proposedEdits.accommodationsToAdd ?? [];

  const isStopAddSelected = (key: string) => stopAddSelection[key] !== false;
  const isStopUpdateSelected = (id: string) => stopUpdateSelection[id] !== false;
  const isStopRemoveSelected = (id: string) => stopRemoveSelection[id] !== false;
  const isBudgetAddSelected = (idx: number) => budgetAddSelection[idx] !== false;
  const isBudgetUpdateSelected = (id: string) =>
    budgetUpdateSelection[id] !== false;
  const isBudgetRemoveSelected = (id: string) =>
    budgetRemoveSelection[id] !== false;
  const isChecklistAddSelected = (idx: number) =>
    checklistAddSelection[idx] !== false;
  const isChecklistRemoveSelected = (id: string) =>
    checklistRemoveSelection[id] !== false;

  const selectedStopsToAdd = stopsToAdd.filter((s) =>
    isStopAddSelected(s.draftStopKey)
  );
  const selectedStopAddKeys = new Set(
    selectedStopsToAdd.map((s) => s.draftStopKey)
  );
  const selectedStopsToUpdate = stopsToUpdate.filter((s) =>
    isStopUpdateSelected(s.stopId)
  );
  const selectedStopsToRemove = stopsToRemove.filter((s) =>
    isStopRemoveSelected(s.stopId)
  );
  const selectedBudgetsToAdd = budgetsToAdd.filter((_, idx) =>
    isBudgetAddSelected(idx)
  );
  const selectedBudgetsToUpdate = budgetsToUpdate.filter((b) =>
    isBudgetUpdateSelected(b.estimateId)
  );
  const selectedBudgetsToRemove = budgetsToRemove.filter((b) =>
    isBudgetRemoveSelected(b.estimateId)
  );
  const selectedChecklistToAdd = checklistToAdd.filter((_, idx) =>
    isChecklistAddSelected(idx)
  );
  const selectedChecklistToRemove = checklistToRemove.filter((c) =>
    isChecklistRemoveSelected(c.itemId)
  );

  const isAccDependencyMet = (linkedDraftStopKey?: string | null) =>
    !linkedDraftStopKey || selectedStopAddKeys.has(linkedDraftStopKey);

  const isAccommodationSelected = (
    idx: number,
    linkedDraftStopKey?: string | null
  ) =>
    isAccDependencyMet(linkedDraftStopKey) &&
    accommodationAddSelection[idx] !== false;

  const selectedAccommodationsToAdd = accommodationsToAdd.filter((a, idx) =>
    isAccommodationSelected(idx, a.linkedDraftStopKey)
  );

  const metadataSelected = hasMetadata && includeMetadata;
  const reorderSelected = reorderedStops.length > 0 && includeReorder;

  const totalItems =
    (hasMetadata ? 1 : 0) +
    stopsToAdd.length +
    stopsToUpdate.length +
    stopsToRemove.length +
    (reorderedStops.length > 0 ? 1 : 0) +
    accommodationsToAdd.length +
    budgetsToAdd.length +
    budgetsToUpdate.length +
    budgetsToRemove.length +
    checklistToAdd.length +
    checklistToRemove.length;

  const selectedCount =
    (metadataSelected ? 1 : 0) +
    selectedStopsToAdd.length +
    selectedStopsToUpdate.length +
    selectedStopsToRemove.length +
    (reorderSelected ? 1 : 0) +
    selectedAccommodationsToAdd.length +
    selectedBudgetsToAdd.length +
    selectedBudgetsToUpdate.length +
    selectedBudgetsToRemove.length +
    selectedChecklistToAdd.length +
    selectedChecklistToRemove.length;

  const hasUnresolvedSelectedStop =
    selectedStopsToAdd.some((s) => s.resolutionStatus !== "Resolved") ||
    selectedStopsToUpdate.some(
      (s) =>
        Boolean(s.newLocationQuery?.trim()) &&
        s.resolutionStatus !== "Resolved"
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
      stopsToAdd: selectedStopsToAdd.length > 0 ? selectedStopsToAdd : null,
      stopsToUpdate:
        selectedStopsToUpdate.length > 0 ? selectedStopsToUpdate : null,
      stopsToRemove:
        selectedStopsToRemove.length > 0 ? selectedStopsToRemove : null,
      reorderedStops: reorderSelected ? reorderedStops : null,
      accommodationsToAdd:
        selectedAccommodationsToAdd.length > 0
          ? selectedAccommodationsToAdd
          : null,
      nonFuelEstimatesToAdd:
        selectedBudgetsToAdd.length > 0 ? selectedBudgetsToAdd : null,
      budgetEstimatesToUpdate:
        selectedBudgetsToUpdate.length > 0 ? selectedBudgetsToUpdate : null,
      budgetEstimatesToRemove:
        selectedBudgetsToRemove.length > 0 ? selectedBudgetsToRemove : null,
      checklistItemsToAdd:
        selectedChecklistToAdd.length > 0 ? selectedChecklistToAdd : null,
      checklistItemsToRemove:
        selectedChecklistToRemove.length > 0 ? selectedChecklistToRemove : null,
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

        {stopsToAdd.length > 0 && (
          <Stack spacing={0.75}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Stops to Add ({stopsToAdd.length}):
            </Typography>
            {stopsToAdd.map((stop) => {
              const checked = isStopAddSelected(stop.draftStopKey);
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
                            setStopAddSelection((prev) => ({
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

        {stopsToUpdate.length > 0 && (
          <Stack spacing={0.75}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Stops to Update ({stopsToUpdate.length}):
            </Typography>
            {stopsToUpdate.map((upd) => {
              const checked = isStopUpdateSelected(upd.stopId);
              const needsPlace = Boolean(upd.newLocationQuery?.trim());
              return (
                <Box
                  key={upd.stopId}
                  sx={{
                    p: 1,
                    borderRadius: 1.5,
                    border: "1px solid",
                    borderColor:
                      !editsApplied && !checked
                        ? "divider"
                        : needsPlace && upd.resolutionStatus !== "Resolved"
                          ? "warning.main"
                          : "info.main",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={0.5}
                    sx={{ alignItems: "center", justifyContent: "space-between" }}
                  >
                    <Stack
                      direction="row"
                      spacing={0.5}
                      sx={{ alignItems: "center" }}
                    >
                      {!editsApplied && (
                        <Checkbox
                          size="small"
                          checked={checked}
                          onChange={(e) =>
                            setStopUpdateSelection((prev) => ({
                              ...prev,
                              [upd.stopId]: e.target.checked,
                            }))
                          }
                          slotProps={{
                            input: {
                              "aria-label": `Include update for stop ${upd.originalName}`,
                            },
                          }}
                          sx={{ p: 0.25 }}
                        />
                      )}
                      <Typography variant="caption" sx={{ fontWeight: 700 }}>
                        {upd.originalName}
                        {upd.updatedName ? ` → ${upd.updatedName}` : ""}
                      </Typography>
                    </Stack>
                    {needsPlace && (
                      <Chip
                        size="small"
                        color={
                          upd.resolutionStatus === "Resolved"
                            ? "success"
                            : "warning"
                        }
                        label={upd.resolutionStatus}
                        sx={{ height: 20, fontSize: "0.66rem" }}
                      />
                    )}
                  </Stack>

                  {upd.updatedCategory && (
                    <Typography variant="caption" sx={{ display: "block" }}>
                      • Category → {upd.updatedCategory}
                    </Typography>
                  )}
                  {(upd.updatedArrivalDate || upd.updatedDepartureDate) && (
                    <Typography variant="caption" sx={{ display: "block" }}>
                      • Dates → {upd.updatedArrivalDate ?? "(unchanged)"} to{" "}
                      {upd.updatedDepartureDate ?? "(unchanged)"}
                    </Typography>
                  )}
                  {upd.updatedNotes !== undefined &&
                    upd.updatedNotes !== null && (
                      <Typography variant="caption" sx={{ display: "block" }}>
                        • Notes updated
                      </Typography>
                    )}
                  {upd.resolvedPlace && (
                    <Typography
                      variant="caption"
                      sx={{ color: "text.secondary", display: "block" }}
                    >
                      • New location: {upd.resolvedPlace.formattedAddress}
                    </Typography>
                  )}

                  {!editsApplied &&
                    checked &&
                    needsPlace &&
                    upd.resolutionStatus !== "Resolved" && (
                      <Stack spacing={0.75} sx={{ mt: 0.75 }}>
                        {(upd.candidatePlaces?.length ?? 0) > 0 && (
                          <Stack
                            direction="row"
                            spacing={0.5}
                            sx={{ flexWrap: "wrap", gap: 0.5 }}
                          >
                            {upd.candidatePlaces!.map((candidate) => (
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
                                    upd.stopId,
                                    candidate
                                  )
                                }
                              />
                            ))}
                          </Stack>
                        )}
                        <PlaceAutocomplete
                          value={null}
                          label={`Verify new location for ${upd.originalName}`}
                          placeholder={`Search Google Places for "${upd.newLocationQuery}"...`}
                          onPlaceSelected={(loc) =>
                            handleManualPlacePick(upd.stopId, loc)
                          }
                        />
                      </Stack>
                    )}
                </Box>
              );
            })}
          </Stack>
        )}

        {stopsToRemove.length > 0 && (
          <Stack spacing={0.75}>
            <Typography
              variant="caption"
              sx={{ fontWeight: 700, color: "error.main" }}
            >
              Stops to Remove ({stopsToRemove.length}):
            </Typography>
            {stopsToRemove.map((rem) => {
              const checked = isStopRemoveSelected(rem.stopId);
              return (
                <Box
                  key={rem.stopId}
                  sx={{
                    p: 1,
                    borderRadius: 1.5,
                    border: "1px solid",
                    borderColor: !editsApplied && !checked ? "divider" : "error.main",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={0.5}
                    sx={{ alignItems: "flex-start" }}
                  >
                    {!editsApplied && (
                      <Checkbox
                        size="small"
                        color="error"
                        checked={checked}
                        onChange={(e) =>
                          setStopRemoveSelection((prev) => ({
                            ...prev,
                            [rem.stopId]: e.target.checked,
                          }))
                        }
                        slotProps={{
                          input: {
                            "aria-label": `Remove stop ${rem.name}`,
                          },
                        }}
                        sx={{ p: 0.25, mt: -0.25 }}
                      />
                    )}
                    <Stack spacing={0.25}>
                      <Typography
                        variant="caption"
                        sx={{ fontWeight: 700, color: "error.light" }}
                      >
                        Remove: {rem.name}
                      </Typography>
                      {rem.reason && (
                        <Typography
                          variant="caption"
                          sx={{ color: "text.secondary" }}
                        >
                          {rem.reason}
                        </Typography>
                      )}
                      {rem.hasLinkedAccommodation && (
                        <Typography
                          variant="caption"
                          sx={{ color: "warning.main", fontWeight: 600 }}
                        >
                          ⚠ Also removes linked stay
                          {rem.linkedAccommodationSummary
                            ? `: ${rem.linkedAccommodationSummary}`
                            : ""}
                        </Typography>
                      )}
                    </Stack>
                  </Stack>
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

        {accommodationsToAdd.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Stays to Add ({accommodationsToAdd.length}):
            </Typography>
            {accommodationsToAdd.map((acc, idx) => {
              const depMet = isAccDependencyMet(acc.linkedDraftStopKey);
              const checked = isAccommodationSelected(
                idx,
                acc.linkedDraftStopKey
              );
              return (
                <Stack
                  key={`${acc.tripStopId ?? acc.linkedDraftStopKey}-${idx}`}
                  direction="row"
                  spacing={0.5}
                  sx={{
                    alignItems: "flex-start",
                    opacity: editsApplied || checked ? 1 : 0.55,
                  }}
                >
                  {!editsApplied && (
                    <Checkbox
                      size="small"
                      disabled={!depMet}
                      checked={checked}
                      onChange={(e) =>
                        setAccommodationAddSelection((prev) => ({
                          ...prev,
                          [idx]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Include stay at ${acc.targetStopName}`,
                        },
                      }}
                      sx={{ p: 0.25, mt: -0.25 }}
                    />
                  )}
                  <Stack spacing={0.1}>
                    <Typography variant="caption">
                      {acc.type} at {acc.targetStopName} ({acc.checkInDate} →{" "}
                      {acc.checkOutDate}) • {acc.estimatedCost}
                    </Typography>
                    {!depMet && (
                      <Typography
                        variant="caption"
                        sx={{ color: "warning.main", fontSize: "0.66rem" }}
                      >
                        Select its new stop above to include this stay.
                      </Typography>
                    )}
                  </Stack>
                </Stack>
              );
            })}
          </Stack>
        )}

        {budgetsToAdd.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Non-Fuel Budget Estimates to Add:
            </Typography>
            {budgetsToAdd.map((est, idx) => {
              const checked = isBudgetAddSelected(idx);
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
                        setBudgetAddSelection((prev) => ({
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

        {budgetsToUpdate.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Budget Estimates to Update:
            </Typography>
            {budgetsToUpdate.map((est) => {
              const checked = isBudgetUpdateSelected(est.estimateId);
              return (
                <Stack
                  key={est.estimateId}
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
                        setBudgetUpdateSelection((prev) => ({
                          ...prev,
                          [est.estimateId]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Include budget update ${est.originalName}`,
                        },
                      }}
                      sx={{ p: 0.25 }}
                    />
                  )}
                  <Typography variant="caption">
                    [{est.category}] {est.originalName}
                    {est.updatedName ? ` → ${est.updatedName}` : ""}
                    {est.updatedAmount !== null &&
                    est.updatedAmount !== undefined
                      ? `: ${est.updatedAmount}`
                      : ""}
                  </Typography>
                </Stack>
              );
            })}
          </Stack>
        )}

        {budgetsToRemove.length > 0 && (
          <Stack spacing={0.25}>
            <Typography
              variant="caption"
              sx={{ fontWeight: 700, color: "error.main" }}
            >
              Budget Estimates to Remove:
            </Typography>
            {budgetsToRemove.map((est) => {
              const checked = isBudgetRemoveSelected(est.estimateId);
              return (
                <Stack
                  key={est.estimateId}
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
                      color="error"
                      checked={checked}
                      onChange={(e) =>
                        setBudgetRemoveSelection((prev) => ({
                          ...prev,
                          [est.estimateId]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Remove budget estimate ${est.name}`,
                        },
                      }}
                      sx={{ p: 0.25 }}
                    />
                  )}
                  <Typography variant="caption" sx={{ color: "error.light" }}>
                    Remove [{est.category}] {est.name} ({est.estimatedAmount})
                  </Typography>
                </Stack>
              );
            })}
          </Stack>
        )}

        {checklistToAdd.length > 0 && (
          <Stack spacing={0.25}>
            <Typography variant="caption" sx={{ fontWeight: 700 }}>
              Checklist Items to Add ({checklistToAdd.length}):
            </Typography>
            {checklistToAdd.map((item, idx) => {
              const checked = isChecklistAddSelected(idx);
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
                        setChecklistAddSelection((prev) => ({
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

        {checklistToRemove.length > 0 && (
          <Stack spacing={0.25}>
            <Typography
              variant="caption"
              sx={{ fontWeight: 700, color: "error.main" }}
            >
              Checklist Items to Remove ({checklistToRemove.length}):
            </Typography>
            {checklistToRemove.map((item) => {
              const checked = isChecklistRemoveSelected(item.itemId);
              return (
                <Stack
                  key={item.itemId}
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
                      color="error"
                      checked={checked}
                      onChange={(e) =>
                        setChecklistRemoveSelection((prev) => ({
                          ...prev,
                          [item.itemId]: e.target.checked,
                        }))
                      }
                      slotProps={{
                        input: {
                          "aria-label": `Remove checklist item ${item.title}`,
                        },
                      }}
                      sx={{ p: 0.25 }}
                    />
                  )}
                  <Typography variant="caption" sx={{ color: "error.light" }}>
                    Remove {item.categoryName}: {item.title}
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
