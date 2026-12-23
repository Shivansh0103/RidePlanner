import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import CloseIcon from "@mui/icons-material/Close";
import DeleteIcon from "@mui/icons-material/Delete";
import {
  Alert,
  Box,
  Button,
  Chip,
  Drawer,
  Fab,
  IconButton,
  Stack,
  Tooltip,
  Typography,
  useTheme,
} from "@mui/material";
import { useRef, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";

import { ApiError } from "@/api/types";

import {
  useApplyProposedTripEdits,
  useDiscussExpeditionPlan,
} from "../hooks/useCopilotMutations";
import { useCopilotStatus } from "../hooks/useCopilotStatus";
import type {
  CopilotChatMessage,
  ProposedTripEditsDto,
  VerifiedPlaceDto,
} from "../types/copilot";
import {
  loadDrawerChatHistory,
  saveDrawerChatHistory,
} from "../utils/copilotStorage";
import { CopilotAdvisoryChat } from "./CopilotAdvisoryChat";

interface GlobalCopilotDrawerProps {
  currentTripId: string | null;
  currentTrip: { id: string; name: string; status: string } | null;
}

export function GlobalCopilotDrawer({
  currentTripId,
  currentTrip,
}: GlobalCopilotDrawerProps) {
  const theme = useTheme();
  const isDark = theme.palette.mode === "dark";
  const location = useLocation();
  const navigate = useNavigate();

  const [open, setOpen] = useState(false);
  const [messagesByScope, setMessagesByScope] = useState<
    Record<string, CopilotChatMessage[]>
  >({});
  const [errorByScope, setErrorByScope] = useState<Record<string, string | null>>({});
  const [fuelRefreshByScope, setFuelRefreshByScope] = useState<
    Record<string, { distanceKm: number | null } | null>
  >({});

  const isOnCopilotPage = location.pathname === "/copilot";
  const scopeKey = currentTripId ? `trip:${currentTripId}` : "global";

  const messages = messagesByScope[scopeKey] ?? loadDrawerChatHistory(scopeKey);
  const chatError = errorByScope[scopeKey] ?? null;

  const { data: statusData } = useCopilotStatus();
  const isCopilotEnabled = statusData?.enabled ?? true;
  const discussMutation = useDiscussExpeditionPlan();
  const applyEditsMutation = useApplyProposedTripEdits();
  const isApplyingRef = useRef(false);

  if (isOnCopilotPage) {
    return null;
  }

  const savedTripSummary = currentTrip
    ? { id: currentTrip.id, name: currentTrip.name, status: currentTrip.status }
    : currentTripId
      ? { id: currentTripId, name: "Current Expedition", status: "Planning" }
      : null;

  const extractFriendlyError = (err: unknown): string => {
    if (err instanceof ApiError) {
      return err.getDisplayMessage(
        "AI Expedition Copilot encountered an unexpected issue."
      );
    }
    if (err instanceof Error) {
      return err.message;
    }
    return "AI Expedition Copilot encountered an unexpected issue.";
  };

  const handleSendMessage = async (message: string) => {
    setErrorByScope((prev) => ({ ...prev, [scopeKey]: null }));
    const userMsg: CopilotChatMessage = {
      id: `user-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`,
      role: "user",
      content: message,
      createdAt: new Date().toISOString(),
    };

    const historyPayload = messages.slice(-12).map((m) => ({
      role: m.role,
      content: m.content,
    }));

    try {
      const response = await discussMutation.mutateAsync({
        request: {
          message,
          history: historyPayload,
          tripId: currentTripId,
        },
      });

      const assistantMsg: CopilotChatMessage = {
        id: `assistant-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`,
        role: "assistant",
        content: response.reply,
        suggestedAction: response.suggestedAction ?? null,
        suggestedActionKind: response.suggestedActionKind ?? null,
        proposedEdits: response.proposedEdits ?? null,
        editsApplied: false,
        createdAt: new Date().toISOString(),
      };

      const next = [...messages, userMsg, assistantMsg].slice(-16);
      setMessagesByScope((prev) => ({ ...prev, [scopeKey]: next }));
      saveDrawerChatHistory(scopeKey, next);
    } catch (err) {
      setErrorByScope((prev) => ({
        ...prev,
        [scopeKey]: extractFriendlyError(err),
      }));
    }
  };

  const handleResolveProposedStop = (
    messageId: string,
    stopKey: string,
    place: VerifiedPlaceDto
  ) => {
    const next = messages.map((msg) => {
      if (msg.id !== messageId || !msg.proposedEdits) {
        return msg;
      }

      const updatedStopsToAdd = msg.proposedEdits.stopsToAdd?.map((stop) =>
        stop.draftStopKey === stopKey
          ? {
              ...stop,
              resolutionStatus: "Resolved" as const,
              resolvedPlace: place,
            }
          : stop
      );

      const updatedStopsToUpdate = msg.proposedEdits.stopsToUpdate?.map((upd) =>
        upd.stopId === stopKey
          ? {
              ...upd,
              resolutionStatus: "Resolved" as const,
              resolvedPlace: place,
            }
          : upd
      );

      return {
        ...msg,
        proposedEdits: {
          ...msg.proposedEdits,
          stopsToAdd: updatedStopsToAdd ?? msg.proposedEdits.stopsToAdd,
          stopsToUpdate: updatedStopsToUpdate ?? msg.proposedEdits.stopsToUpdate,
        },
      };
    });

    setMessagesByScope((prev) => ({ ...prev, [scopeKey]: next }));
    saveDrawerChatHistory(scopeKey, next);
  };

  const handleApproveProposedEdits = async (
    messageId: string,
    edits: ProposedTripEditsDto
  ) => {
    if (
      !currentTripId ||
      applyEditsMutation.isPending ||
      isApplyingRef.current
    ) {
      return;
    }

    isApplyingRef.current = true;
    setErrorByScope((prev) => ({ ...prev, [scopeKey]: null }));

    try {
      const result = await applyEditsMutation.mutateAsync({
        tripId: currentTripId,
        request: { proposedEdits: edits },
      });

      const next = messages.map((msg) =>
        msg.id === messageId
          ? { ...msg, proposedEdits: edits, editsApplied: true }
          : msg
      );
      setMessagesByScope((prev) => ({ ...prev, [scopeKey]: next }));
      saveDrawerChatHistory(scopeKey, next);

      if (result.routeChanged) {
        setFuelRefreshByScope((prev) => ({
          ...prev,
          [scopeKey]: {
            distanceKm: result.updatedRouteDistanceKm ?? null,
          },
        }));
      }
    } catch (err) {
      setErrorByScope((prev) => ({
        ...prev,
        [scopeKey]: extractFriendlyError(err),
      }));
    } finally {
      isApplyingRef.current = false;
    }
  };

  const handleDismissProposedEdits = (messageId: string) => {
    const next = messages.map((msg) =>
      msg.id === messageId ? { ...msg, proposedEdits: null } : msg
    );
    setMessagesByScope((prev) => ({ ...prev, [scopeKey]: next }));
    saveDrawerChatHistory(scopeKey, next);
  };

  const handleApplySuggestedAction = (actionText: string) => {
    setOpen(false);
    navigate("/copilot", {
      state: { initialPrompt: actionText },
    });
  };

  const fuelRefreshNotice = fuelRefreshByScope[scopeKey] ?? null;

  const handleOpenBudgetTab = () => {
    if (!currentTripId) {
      return;
    }
    setFuelRefreshByScope((prev) => ({ ...prev, [scopeKey]: null }));
    setOpen(false);
    navigate(`/trips/${currentTripId}?tab=budget`);
  };

  const handleClearChat = () => {
    setMessagesByScope((prev) => ({ ...prev, [scopeKey]: [] }));
    saveDrawerChatHistory(scopeKey, []);
    setErrorByScope((prev) => ({ ...prev, [scopeKey]: null }));
    setFuelRefreshByScope((prev) => ({ ...prev, [scopeKey]: null }));
  };

  return (
    <>
      <Tooltip
        title={
          savedTripSummary
            ? `Ask AI Copilot about ${savedTripSummary.name}`
            : "Ask AI Expedition Copilot"
        }
      >
        <Fab
          variant="extended"
          aria-label="Open AI Copilot Assistant"
          onClick={() => setOpen(true)}
          sx={{
            position: "fixed",
            bottom: { xs: 20, md: 28 },
            right: { xs: 16, md: 28 },
            zIndex: (t) => t.zIndex.drawer + 1,
            bgcolor: "#6366f1",
            color: "#ffffff",
            fontWeight: 700,
            textTransform: "none",
            px: 2.25,
            boxShadow: isDark
              ? "0 8px 24px rgba(99, 102, 241, 0.45)"
              : "0 8px 24px rgba(79, 70, 229, 0.3)",
            "&:hover": {
              bgcolor: "#4f46e5",
            },
          }}
        >
          <AutoAwesomeIcon sx={{ mr: 1, fontSize: 19 }} />
          Ask Copilot
        </Fab>
      </Tooltip>

      <Drawer
        anchor="right"
        open={open}
        onClose={() => setOpen(false)}
        slotProps={{
          paper: {
            sx: {
              width: { xs: "100%", sm: 430 },
              bgcolor: "background.paper",
              borderLeft: "1px solid",
              borderColor: "divider",
              display: "flex",
              flexDirection: "column",
            },
          },
        }}
      >
        {/* Drawer Header */}
        <Box
          sx={{
            p: 2,
            borderBottom: "1px solid",
            borderColor: "divider",
            display: "flex",
            alignItems: "center",
            justifyContent: "space-between",
            gap: 1,
          }}
        >
          <Stack direction="row" spacing={1.25} sx={{ alignItems: "center", minWidth: 0 }}>
            <Box
              sx={{
                width: 34,
                height: 34,
                borderRadius: 2,
                bgcolor: "rgba(99, 102, 241, 0.14)",
                border: "1px solid rgba(99, 102, 241, 0.35)",
                color: "#818cf8",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                flexShrink: 0,
              }}
            >
              <AutoAwesomeIcon fontSize="small" />
            </Box>
            <Box sx={{ minWidth: 0 }}>
              <Typography
                variant="subtitle1"
                sx={{
                  fontFamily: '"Outfit", sans-serif',
                  fontWeight: 800,
                  lineHeight: 1.2,
                }}
              >
                Copilot Assistant
              </Typography>
              <Chip
                size="small"
                label={
                  savedTripSummary
                    ? `Context: ${savedTripSummary.name}`
                    : "General Expedition Q&A"
                }
                sx={{
                  mt: 0.4,
                  maxWidth: 230,
                  fontFamily: '"JetBrains Mono", monospace',
                  fontSize: "0.66rem",
                  height: 20,
                }}
              />
            </Box>
          </Stack>

          <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
            {messages.length > 0 && (
              <Tooltip title="Clear chat">
                <IconButton
                  size="small"
                  onClick={handleClearChat}
                  disabled={discussMutation.isPending}
                  aria-label="Clear drawer chat"
                >
                  <DeleteIcon fontSize="small" />
                </IconButton>
              </Tooltip>
            )}
            <IconButton
              size="small"
              onClick={() => setOpen(false)}
              aria-label="Close AI Copilot Assistant"
            >
              <CloseIcon fontSize="small" />
            </IconButton>
          </Stack>
        </Box>

        {/* Post-Edit Route & Fuel Refresh Notice */}
        {fuelRefreshNotice && currentTripId && (
          <Alert
            severity="info"
            onClose={() =>
              setFuelRefreshByScope((prev) => ({ ...prev, [scopeKey]: null }))
            }
            action={
              <Button
                color="inherit"
                size="small"
                onClick={handleOpenBudgetTab}
                sx={{ textTransform: "none", fontWeight: 700 }}
              >
                Open Budget &amp; Costs
              </Button>
            }
            sx={{ mx: 2, mt: 1.5, borderRadius: 2 }}
          >
            {fuelRefreshNotice.distanceKm !== null
              ? `Route updated (now ${fuelRefreshNotice.distanceKm.toFixed(1)} km). Refresh your fuel estimate to match.`
              : "Your route stops changed. Open Budget & Costs to refresh your fuel estimate."}
          </Alert>
        )}

        {/* Scrollable Chat Area */}
        <Box sx={{ flex: 1, minHeight: 0, p: 2, display: "flex", flexDirection: "column" }}>
          <CopilotAdvisoryChat
            variant="drawer"
            messages={messages}
            draft={null}
            savedTrip={savedTripSummary}
            isCopilotEnabled={isCopilotEnabled}
            isSending={discussMutation.isPending}
            isBusyWithDraft={false}
            isApplyingEdits={applyEditsMutation.isPending}
            chatError={chatError}
            onSendMessage={handleSendMessage}
            onApplySuggestedAction={(actionText) =>
              handleApplySuggestedAction(actionText)
            }
            onApproveProposedEdits={handleApproveProposedEdits}
            onDismissProposedEdits={handleDismissProposedEdits}
            onResolveProposedStop={handleResolveProposedStop}
            onClearChat={handleClearChat}
          />
        </Box>

        {/* Footer Shortcut */}
        <Box
          sx={{
            px: 2,
            py: 1.25,
            borderTop: "1px solid",
            borderColor: "divider",
            display: "flex",
            alignItems: "center",
            justifyContent: "space-between",
          }}
        >
          <Typography variant="caption" sx={{ color: "text.secondary" }}>
            Advisory only — edits save via your Cockpit tabs.
          </Typography>
          <Button
            size="small"
            onClick={() => {
              setOpen(false);
              navigate("/copilot");
            }}
            sx={{ textTransform: "none", fontWeight: 700 }}
          >
            New AI Trip →
          </Button>
        </Box>
      </Drawer>
    </>
  );
}
