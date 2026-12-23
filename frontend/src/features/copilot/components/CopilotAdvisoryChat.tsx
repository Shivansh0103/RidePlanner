import AutoFixHighIcon from "@mui/icons-material/AutoFixHigh";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import DeleteIcon from "@mui/icons-material/Delete";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import ForumIcon from "@mui/icons-material/Forum";
import SendIcon from "@mui/icons-material/Send";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Collapse,
  Divider,
  IconButton,
  Paper,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import { useState } from "react";

import { PlaceAutocomplete } from "@/shared/maps";
import type { PlaceLocation } from "@/shared/maps/types/place";

import {
  COPILOT_MAX_CHAT_LENGTH,
  discussMessageSchema,
} from "../schemas/copilotSchemas";
import type {
  CopilotChatMessage,
  ExpeditionDraftDto,
  ProposedTripEditsDto,
  VerifiedPlaceDto,
} from "../types/copilot";

interface CopilotAdvisoryChatProps {
  messages: CopilotChatMessage[];
  draft: ExpeditionDraftDto | null;
  savedTrip?: { id: string; name: string; status: string } | null;
  variant?: "card" | "drawer";
  isCopilotEnabled: boolean;
  isSending: boolean;
  isBusyWithDraft: boolean;
  isApplyingEdits?: boolean;
  chatError: string | null;
  onSendMessage: (message: string) => void;
  onApplySuggestedAction: (
    actionText: string,
    kind: "Prompt" | "Refine"
  ) => void;
  onApproveProposedEdits?: (
    messageId: string,
    edits: ProposedTripEditsDto
  ) => void;
  onDismissProposedEdits?: (messageId: string) => void;
  onResolveProposedStop?: (
    messageId: string,
    stopKey: string,
    place: VerifiedPlaceDto
  ) => void;
  onClearChat: () => void;
}

const PRE_DRAFT_STARTERS = [
  "Are 2 days enough for this ride?",
  "What is the best time of day to start?",
  "How many km per day is comfortable here?",
];

const POST_DRAFT_STARTERS = [
  "Is the daily riding pace realistic?",
  "Any bottlenecks or buffer-day risks in this draft?",
  "Should I split any long day with an extra stay?",
];

const SAVED_TRIP_STARTERS = [
  "What critical gear or prep items am I missing?",
  "Add a breakfast stop and rain gear checklist item",
  "Should I extend by 1 day and add toll budget?",
];

export function CopilotAdvisoryChat({
  messages,
  draft,
  savedTrip = null,
  variant = "card",
  isCopilotEnabled,
  isSending,
  isBusyWithDraft,
  isApplyingEdits = false,
  chatError,
  onSendMessage,
  onApplySuggestedAction,
  onApproveProposedEdits,
  onDismissProposedEdits,
  onResolveProposedStop,
  onClearChat,
}: CopilotAdvisoryChatProps) {
  const [expanded, setExpanded] = useState(true);
  const [input, setInput] = useState("");
  const [validationError, setValidationError] = useState<string | null>(null);

  const handleManualPlacePick = (
    messageId: string,
    stopKey: string,
    location: PlaceLocation | null
  ) => {
    if (
      !location ||
      !location.placeId ||
      location.coordinates.latitude === null ||
      location.coordinates.longitude === null ||
      !onResolveProposedStop
    ) {
      return;
    }

    onResolveProposedStop(messageId, stopKey, {
      placeId: location.placeId,
      displayName: location.displayName || location.formattedAddress,
      formattedAddress: location.formattedAddress,
      latitude: location.coordinates.latitude,
      longitude: location.coordinates.longitude,
    });
  };

  const starters = savedTrip
    ? SAVED_TRIP_STARTERS
    : draft
      ? POST_DRAFT_STARTERS
      : PRE_DRAFT_STARTERS;
  const isDrawer = variant === "drawer";
  const totalDraftDays = draft
    ? Math.max(
        1,
        Math.round(
          (new Date(draft.metadata.endDate).getTime() -
            new Date(draft.metadata.startDate).getTime()) /
            (1000 * 60 * 60 * 24)
        ) + 1
      )
    : null;

  const submitMessage = (rawText: string) => {
    const parsed = discussMessageSchema.safeParse({ message: rawText });
    if (!parsed.success) {
      setValidationError(
        parsed.error.issues[0]?.message ?? "Enter a valid question."
      );
      return;
    }

    setValidationError(null);
    setInput("");
    onSendMessage(parsed.data.message);
  };

  const handleSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    submitMessage(input);
  };

  return (
    <Paper
      className={isDrawer ? undefined : "neo-convex"}
      elevation={isDrawer ? 0 : undefined}
      sx={{
        p: isDrawer ? 0 : { xs: 2, sm: 3 },
        borderRadius: isDrawer ? 0 : 3,
        bgcolor: isDrawer ? "transparent" : "background.paper",
        border: isDrawer ? "none" : "1px solid",
        borderColor: "divider",
        height: isDrawer ? "100%" : undefined,
        display: isDrawer ? "flex" : undefined,
        flexDirection: isDrawer ? "column" : undefined,
      }}
    >
      <Stack spacing={2} sx={isDrawer ? { flex: 1, minHeight: 0 } : undefined}>
        {/* Header Bar */}
        {!isDrawer && (
          <Stack
            direction="row"
            spacing={1.5}
            sx={{ justifyContent: "space-between", alignItems: "center" }}
          >
            <Stack
              direction="row"
              spacing={1.25}
              sx={{ alignItems: "center", cursor: "pointer" }}
              onClick={() => setExpanded((prev) => !prev)}
            >
              <Box
                sx={{
                  width: 34,
                  height: 34,
                  borderRadius: 2,
                  bgcolor: "rgba(99, 102, 241, 0.14)",
                  border: "1px solid rgba(99, 102, 241, 0.3)",
                  color: "#818cf8",
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "center",
                }}
              >
                <ForumIcon fontSize="small" />
              </Box>
              <Box>
                <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
                  <Typography
                    variant="subtitle1"
                    sx={{
                      fontFamily: '"Outfit", sans-serif',
                      fontWeight: 800,
                    }}
                  >
                    Discuss Plan with Copilot
                  </Typography>
                  <Chip
                    size="small"
                    label={
                      savedTrip
                        ? `Trip: ${savedTrip.name}`
                        : draft
                          ? `Draft v${draft.revision} • ${totalDraftDays}d`
                          : "Pre-Draft Q&A"
                    }
                    sx={{
                      fontFamily: '"JetBrains Mono", monospace',
                      fontSize: "0.68rem",
                      height: 22,
                    }}
                  />
                </Stack>
                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                  {savedTrip
                    ? "Advising on your saved expedition — edit directly in the Cockpit tabs."
                    : "Ask about trip duration, pacing, fatigue, stops, or logistics before or after generating — chat stays advisory until you act."}
                </Typography>
              </Box>
            </Stack>

            <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
              {messages.length > 0 && (
                <Tooltip title="Clear discussion history">
                  <IconButton
                    size="small"
                    onClick={onClearChat}
                    disabled={isSending}
                    aria-label="Clear chat"
                  >
                    <DeleteIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              )}
              <IconButton
                size="small"
                onClick={() => setExpanded((prev) => !prev)}
                aria-label={expanded ? "Collapse discussion" : "Expand discussion"}
              >
                {expanded ? <ExpandLessIcon /> : <ExpandMoreIcon />}
              </IconButton>
            </Stack>
          </Stack>
        )}

        <Collapse
          in={isDrawer ? true : expanded}
          sx={
            isDrawer
              ? {
                  flex: 1,
                  minHeight: 0,
                  display: "flex",
                  flexDirection: "column",
                  "& .MuiCollapse-wrapper, & .MuiCollapse-wrapperInner": {
                    flex: 1,
                    display: "flex",
                    flexDirection: "column",
                    minHeight: 0,
                  },
                }
              : undefined
          }
        >
          <Stack spacing={2} sx={isDrawer ? { flex: 1, minHeight: 0 } : undefined}>
            {!isCopilotEnabled && (
              <Alert severity="info">
                Advisory chat is unavailable while AI Expedition Copilot is
                disabled.
              </Alert>
            )}

            {chatError && <Alert severity="warning">{chatError}</Alert>}

            {/* Starter Question Chips when empty */}
            {messages.length === 0 && (
              <Stack direction="row" spacing={1} sx={{ flexWrap: "wrap", gap: 1 }}>
                {starters.map((question) => (
                  <Chip
                    key={question}
                    label={question}
                    clickable
                    disabled={!isCopilotEnabled || isSending}
                    onClick={() => submitMessage(question)}
                    variant="outlined"
                    size="small"
                    sx={{ fontWeight: 600 }}
                  />
                ))}
              </Stack>
            )}

            {/* Chat Feed */}
            {messages.length > 0 && (
              <Stack
                spacing={1.5}
                sx={{
                  maxHeight: isDrawer ? undefined : 340,
                  flex: isDrawer ? 1 : undefined,
                  minHeight: isDrawer ? 0 : undefined,
                  overflowY: "auto",
                  p: 1.5,
                  borderRadius: 2,
                  bgcolor: "background.default",
                  border: "1px solid",
                  borderColor: "divider",
                }}
              >
                {messages.map((msg) => {
                  const isUser = msg.role === "user";
                  return (
                    <Box
                      key={msg.id}
                      sx={{
                        alignSelf: isUser ? "flex-end" : "flex-start",
                        maxWidth: "88%",
                        p: 1.5,
                        borderRadius: 2,
                        bgcolor: isUser
                          ? "rgba(99, 102, 241, 0.16)"
                          : "background.paper",
                        border: "1px solid",
                        borderColor: isUser
                          ? "rgba(99, 102, 241, 0.4)"
                          : "divider",
                      }}
                    >
                      <Typography
                        variant="caption"
                        sx={{
                          fontFamily: '"JetBrains Mono", monospace',
                          fontWeight: 700,
                          color: isUser ? "primary.light" : "text.secondary",
                          display: "block",
                          mb: 0.5,
                        }}
                      >
                        {isUser ? "YOU" : "COPILOT ADVISOR"}
                      </Typography>
                      <Typography
                        variant="body2"
                        sx={{ whiteSpace: "pre-line", lineHeight: 1.55 }}
                      >
                        {msg.content}
                      </Typography>

                      {!isUser &&
                        msg.suggestedAction &&
                        msg.suggestedActionKind && (
                          <Box
                            sx={{
                              mt: 1.25,
                              pt: 1,
                              borderTop: "1px dashed",
                              borderColor: "divider",
                            }}
                          >
                            <Typography
                              variant="caption"
                              sx={{
                                color: "text.secondary",
                                display: "block",
                                mb: 0.75,
                              }}
                            >
                              Suggested change: {msg.suggestedAction}
                            </Typography>
                            <Button
                              size="small"
                              variant="outlined"
                              startIcon={<AutoFixHighIcon />}
                              disabled={isSending || isBusyWithDraft}
                              onClick={() =>
                                onApplySuggestedAction(
                                  msg.suggestedAction!,
                                  msg.suggestedActionKind!
                                )
                              }
                              sx={{
                                textTransform: "none",
                                fontWeight: 700,
                                fontSize: "0.75rem",
                              }}
                            >
                              {msg.suggestedActionKind === "Refine" && draft
                                ? "Apply to Draft"
                                : "Use in Expedition Prompt"}
                            </Button>
                          </Box>
                        )}

                      {!isUser &&
                        msg.proposedEdits &&
                        savedTrip && (
                          <Box
                            className="neo-inset"
                            sx={{
                              mt: 1.5,
                              p: 1.5,
                              borderRadius: 2,
                              border: "1px solid",
                              borderColor: msg.editsApplied
                                ? "success.main"
                                : "primary.main",
                              bgcolor: "background.default",
                            }}
                          >
                            <Stack spacing={1.25}>
                              <Stack
                                direction="row"
                                spacing={1}
                                sx={{
                                  justifyContent: "space-between",
                                  alignItems: "center",
                                }}
                              >
                                <Typography
                                  variant="caption"
                                  sx={{
                                    fontFamily: '"JetBrains Mono", monospace',
                                    fontWeight: 800,
                                    color: msg.editsApplied
                                      ? "success.main"
                                      : "primary.light",
                                  }}
                                >
                                  {msg.editsApplied
                                    ? "APPLIED TO EXPEDITION"
                                    : "PROPOSED TRIP UPDATES"}
                                </Typography>
                                {msg.editsApplied && (
                                  <CheckCircleIcon
                                    color="success"
                                    sx={{ fontSize: 16 }}
                                  />
                                )}
                              </Stack>

                              <Typography
                                variant="caption"
                                sx={{ color: "text.secondary" }}
                              >
                                {msg.proposedEdits.summary}
                              </Typography>

                              <Divider />

                              {msg.proposedEdits.metadataUpdate && (
                                <Stack spacing={0.25}>
                                  <Typography
                                    variant="caption"
                                    sx={{ fontWeight: 700 }}
                                  >
                                    Trip Metadata:
                                  </Typography>
                                  {msg.proposedEdits.metadataUpdate
                                    .updatedName && (
                                    <Typography variant="caption">
                                      • Name →{" "}
                                      {
                                        msg.proposedEdits.metadataUpdate
                                          .updatedName
                                      }
                                    </Typography>
                                  )}
                                  {(msg.proposedEdits.metadataUpdate
                                    .updatedStartDate ||
                                    msg.proposedEdits.metadataUpdate
                                      .updatedEndDate) && (
                                    <Typography variant="caption">
                                      • Dates →{" "}
                                      {msg.proposedEdits.metadataUpdate
                                        .updatedStartDate ?? "(unchanged)"}{" "}
                                      to{" "}
                                      {msg.proposedEdits.metadataUpdate
                                        .updatedEndDate ?? "(unchanged)"}
                                    </Typography>
                                  )}
                                  {msg.proposedEdits.metadataUpdate
                                    .updatedDescription && (
                                    <Typography variant="caption">
                                      • Description updated
                                    </Typography>
                                  )}
                                </Stack>
                              )}

                              {(msg.proposedEdits.stopsToAdd?.length ?? 0) >
                                0 && (
                                <Stack spacing={0.75}>
                                  <Typography
                                    variant="caption"
                                    sx={{ fontWeight: 700 }}
                                  >
                                    Stops to Add (
                                    {msg.proposedEdits.stopsToAdd!.length}):
                                  </Typography>
                                  {msg.proposedEdits.stopsToAdd!.map((stop) => (
                                    <Box
                                      key={stop.draftStopKey}
                                      sx={{
                                        p: 1,
                                        borderRadius: 1.5,
                                        border: "1px solid",
                                        borderColor:
                                          stop.resolutionStatus === "Resolved"
                                            ? "success.main"
                                            : "warning.main",
                                      }}
                                    >
                                      <Stack
                                        direction="row"
                                        spacing={0.75}
                                        sx={{
                                          alignItems: "center",
                                          justifyContent: "space-between",
                                        }}
                                      >
                                        <Typography
                                          variant="caption"
                                          sx={{ fontWeight: 700 }}
                                        >
                                          Day {stop.dayNumber}: {stop.name} (
                                          {stop.category})
                                          {stop.insertAfterDisplayOrder !==
                                            null &&
                                            stop.insertAfterDisplayOrder !==
                                              undefined && (
                                              <Box
                                                component="span"
                                                sx={{
                                                  ml: 0.75,
                                                  color: "primary.light",
                                                  fontWeight: 600,
                                                }}
                                              >
                                                •{" "}
                                                {stop.insertAfterDisplayOrder ===
                                                0
                                                  ? "Insert at start"
                                                  : `After Stop #${stop.insertAfterDisplayOrder}`}
                                              </Box>
                                            )}
                                        </Typography>
                                        <Chip
                                          size="small"
                                          icon={
                                            stop.resolutionStatus ===
                                            "Resolved" ? (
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

                                      {!msg.editsApplied &&
                                        stop.resolutionStatus !== "Resolved" && (
                                          <Stack spacing={0.75} sx={{ mt: 0.75 }}>
                                            {stop.candidatePlaces.length > 0 && (
                                              <Stack
                                                direction="row"
                                                spacing={0.5}
                                                sx={{
                                                  flexWrap: "wrap",
                                                  gap: 0.5,
                                                }}
                                              >
                                                {stop.candidatePlaces.map(
                                                  (candidate) => (
                                                    <Chip
                                                      key={candidate.placeId}
                                                      size="small"
                                                      clickable
                                                      color="warning"
                                                      variant="outlined"
                                                      label={
                                                        candidate.displayName
                                                      }
                                                      onClick={() =>
                                                        onResolveProposedStop?.(
                                                          msg.id,
                                                          stop.draftStopKey,
                                                          candidate
                                                        )
                                                      }
                                                    />
                                                  )
                                                )}
                                              </Stack>
                                            )}
                                            <PlaceAutocomplete
                                              value={null}
                                              label={`Verify location for ${stop.name}`}
                                              placeholder={`Search Google Places for "${stop.searchQuery}"...`}
                                              onPlaceSelected={(loc) =>
                                                handleManualPlacePick(
                                                  msg.id,
                                                  stop.draftStopKey,
                                                  loc
                                                )
                                              }
                                            />
                                          </Stack>
                                        )}
                                    </Box>
                                  ))}
                                </Stack>
                              )}

                              {(msg.proposedEdits.reorderedStops?.length ?? 0) >
                                0 && (
                                <Stack spacing={0.25}>
                                  <Typography
                                    variant="caption"
                                    sx={{ fontWeight: 700 }}
                                  >
                                    Proposed Stop Order:
                                  </Typography>
                                  {msg.proposedEdits.reorderedStops!
                                    .slice()
                                    .sort(
                                      (a, b) =>
                                        a.newDisplayOrder - b.newDisplayOrder
                                    )
                                    .map((item) => (
                                      <Typography
                                        key={item.stopId}
                                        variant="caption"
                                      >
                                        • #{item.newDisplayOrder} {item.name}
                                      </Typography>
                                    ))}
                                </Stack>
                              )}

                              {(msg.proposedEdits.nonFuelEstimatesToAdd
                                ?.length ?? 0) > 0 && (
                                <Stack spacing={0.25}>
                                  <Typography
                                    variant="caption"
                                    sx={{ fontWeight: 700 }}
                                  >
                                    Non-Fuel Budget Estimates:
                                  </Typography>
                                  {msg.proposedEdits.nonFuelEstimatesToAdd!.map(
                                    (est, idx) => (
                                      <Typography
                                        key={`${est.category}-${idx}`}
                                        variant="caption"
                                      >
                                        • [{est.category}] {est.name}:{" "}
                                        {est.estimatedAmount}
                                      </Typography>
                                    )
                                  )}
                                </Stack>
                              )}

                              {(msg.proposedEdits.checklistItemsToAdd?.length ??
                                0) > 0 && (
                                <Stack spacing={0.25}>
                                  <Typography
                                    variant="caption"
                                    sx={{ fontWeight: 700 }}
                                  >
                                    Checklist Items (
                                    {
                                      msg.proposedEdits.checklistItemsToAdd!
                                        .length
                                    }
                                    ):
                                  </Typography>
                                  {msg.proposedEdits.checklistItemsToAdd!.map(
                                    (item, idx) => (
                                      <Typography
                                        key={`${item.categoryName}-${idx}`}
                                        variant="caption"
                                      >
                                        • {item.categoryName}: {item.title}{" "}
                                        {item.isRequired ? "(Required)" : ""}
                                      </Typography>
                                    )
                                  )}
                                </Stack>
                              )}

                              {!msg.editsApplied && (
                                <Stack
                                  direction="row"
                                  spacing={1}
                                  sx={{ pt: 0.5 }}
                                >
                                  <Button
                                    size="small"
                                    variant="contained"
                                    color="success"
                                    disabled={
                                      isApplyingEdits ||
                                      isSending ||
                                      (msg.proposedEdits.stopsToAdd?.some(
                                        (s) => s.resolutionStatus !== "Resolved"
                                      ) ??
                                        false)
                                    }
                                    onClick={() =>
                                      onApproveProposedEdits?.(
                                        msg.id,
                                        msg.proposedEdits!
                                      )
                                    }
                                    sx={{
                                      textTransform: "none",
                                      fontWeight: 700,
                                      fontSize: "0.75rem",
                                    }}
                                  >
                                    {isApplyingEdits
                                      ? "Applying..."
                                      : "Approve & Apply Edits"}
                                  </Button>
                                  <Button
                                    size="small"
                                    variant="text"
                                    color="inherit"
                                    disabled={isApplyingEdits}
                                    onClick={() =>
                                      onDismissProposedEdits?.(msg.id)
                                    }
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
                        )}
                    </Box>
                  );
                })}

                {isSending && (
                  <Stack
                    direction="row"
                    spacing={1}
                    sx={{ alignItems: "center", px: 1, py: 0.5 }}
                  >
                    <CircularProgress size={14} />
                    <Typography variant="caption" sx={{ color: "text.secondary" }}>
                      Copilot is thinking...
                    </Typography>
                  </Stack>
                )}
              </Stack>
            )}

            {/* Question Composer */}
            <Box component="form" onSubmit={handleSubmit}>
              <Stack direction={{ xs: "column", sm: "row" }} spacing={1.25}>
                <TextField
                  fullWidth
                  size="small"
                  value={input}
                  onChange={(e) => {
                    setInput(e.target.value);
                    if (validationError) setValidationError(null);
                  }}
                  placeholder={
                    savedTrip
                      ? `Ask about ${savedTrip.name} (stops, budget, checklist, pacing...)`
                      : draft
                        ? "Ask about your draft (e.g., Is Day 2 too long? Should I add a buffer stop?)"
                        : "Ask before generating (e.g., Are 2 days enough for Delhi to Jaipur?)"
                  }
                  disabled={!isCopilotEnabled || isSending}
                  error={Boolean(validationError)}
                  helperText={validationError}
                  slotProps={{
                    htmlInput: {
                      maxLength: COPILOT_MAX_CHAT_LENGTH,
                      "aria-label": "Discuss plan with Copilot",
                    },
                  }}
                />
                <Button
                  type="submit"
                  variant="contained"
                  endIcon={<SendIcon />}
                  disabled={
                    !isCopilotEnabled || isSending || input.trim().length === 0
                  }
                  sx={{
                    minWidth: 112,
                    height: 40,
                    bgcolor: "#6366f1",
                    color: "#ffffff",
                    fontWeight: 700,
                    textTransform: "none",
                    "&:hover": { bgcolor: "#4f46e5" },
                  }}
                >
                  {isSending ? "Asking..." : "Ask AI"}
                </Button>
              </Stack>
            </Box>
          </Stack>
        </Collapse>
      </Stack>
    </Paper>
  );
}
