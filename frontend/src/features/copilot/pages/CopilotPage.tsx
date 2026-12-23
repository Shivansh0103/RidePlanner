import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import EditNoteIcon from "@mui/icons-material/EditNote";
import RefreshIcon from "@mui/icons-material/Refresh";
import WarningAmberRoundedIcon from "@mui/icons-material/WarningAmberRounded";
import {
  Box,
  Button,
  Container,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import { useRef, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";

import { ApiError } from "@/api/types";
import { useProfile } from "@/features/profile";
import { BreadcrumbsBar } from "@/shared/components";

import { CopilotAdvisoryChat } from "../components/CopilotAdvisoryChat";
import { CopilotDraftReview } from "../components/CopilotDraftReview";
import { CopilotLoadingStepper } from "../components/CopilotLoadingStepper";
import { CopilotPromptPanel } from "../components/CopilotPromptPanel";
import {
  useApproveExpeditionDraft,
  useDiscussExpeditionPlan,
  useGenerateExpeditionDraft,
  useRefineExpeditionDraft,
} from "../hooks/useCopilotMutations";
import { useCopilotSession } from "../hooks/useCopilotSession";
import { useCopilotStatus } from "../hooks/useCopilotStatus";
import type {
  CopilotChatMessage,
  GenerateExpeditionDraftRequest,
} from "../types/copilot";

interface CopilotLocationState {
  initialPrompt?: string;
}

export default function CopilotPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const routeState = location.state as CopilotLocationState | undefined;

  const { data: statusData, isLoading: isStatusLoading } = useCopilotStatus();
  const { data: profile } = useProfile();

  const {
    prompt,
    draft,
    approvalRequestId,
    chatMessages,
    setPrompt,
    setDraft,
    updateDraft,
    appendChatMessages,
    clearChat,
    discardDraft,
    clearAll,
  } = useCopilotSession(routeState?.initialPrompt);

  const generateMutation = useGenerateExpeditionDraft();
  const refineMutation = useRefineExpeditionDraft();
  const approveMutation = useApproveExpeditionDraft();
  const discussMutation = useDiscussExpeditionPlan();

  const abortControllerRef = useRef<AbortController | null>(null);
  const isApprovingRef = useRef(false);
  const [lastRequest, setLastRequest] =
    useState<GenerateExpeditionDraftRequest | null>(null);
  const [lastRefineInstruction, setLastRefineInstruction] = useState<
    string | null
  >(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [errorCanRetry, setErrorCanRetry] = useState(false);
  const [chatError, setChatError] = useState<string | null>(null);

  const isCopilotEnabled = statusData?.enabled ?? true;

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

  const handleSwitchToManual = () => {
    navigate("/trips/new", {
      state: {
        prefill: draft
          ? {
              name: draft.metadata.name,
              description: draft.metadata.description ?? "",
              startDate: draft.metadata.startDate,
              endDate: draft.metadata.endDate,
            }
          : prompt.trim()
            ? {
                name: "",
                description: prompt.trim().slice(0, 500),
              }
            : undefined,
      },
    });
  };

  const handleGenerate = async (request: GenerateExpeditionDraftRequest) => {
    abortControllerRef.current?.abort();
    const controller = new AbortController();
    abortControllerRef.current = controller;

    setLastRequest(request);
    setLastRefineInstruction(null);
    setErrorMessage(null);
    setErrorCanRetry(false);

    try {
      const generated = await generateMutation.mutateAsync({
        request,
        signal: controller.signal,
      });
      setDraft(generated);
    } catch (err) {
      if (controller.signal.aborted) {
        return;
      }
      setErrorMessage(extractFriendlyError(err));
      setErrorCanRetry(true);
    }
  };

  const handleRefine = async (instruction: string) => {
    if (!draft) return;

    abortControllerRef.current?.abort();
    const controller = new AbortController();
    abortControllerRef.current = controller;

    setLastRefineInstruction(instruction);
    setErrorMessage(null);
    setErrorCanRetry(false);

    try {
      const refined = await refineMutation.mutateAsync({
        request: { currentDraft: draft, instruction },
        signal: controller.signal,
      });
      setDraft(refined);
    } catch (err) {
      if (controller.signal.aborted) {
        return;
      }
      setErrorMessage(extractFriendlyError(err));
      setErrorCanRetry(true);
    }
  };

  const handleApprove = async () => {
    if (
      !draft ||
      !approvalRequestId ||
      approveMutation.isPending ||
      isApprovingRef.current
    ) {
      return;
    }

    isApprovingRef.current = true;
    setErrorMessage(null);
    setErrorCanRetry(false);

    try {
      const createdTrip = await approveMutation.mutateAsync({
        request: { approvalRequestId, draft },
      });
      clearAll();
      navigate(`/trips/${createdTrip.id}`);
    } catch (err) {
      setErrorMessage(extractFriendlyError(err));
      setErrorCanRetry(false);
    } finally {
      isApprovingRef.current = false;
    }
  };

  const handleCancelActiveRequest = () => {
    abortControllerRef.current?.abort();
    abortControllerRef.current = null;
  };

  const handleDiscuss = async (message: string) => {
    setChatError(null);
    const now = new Date().toISOString();
    const userMessage: CopilotChatMessage = {
      id: `user-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`,
      role: "user",
      content: message,
      createdAt: now,
    };

    const historyPayload = chatMessages.slice(-12).map((m) => ({
      role: m.role,
      content: m.content,
    }));

    try {
      const response = await discussMutation.mutateAsync({
        request: {
          message,
          history: historyPayload,
          currentDraft: draft,
          currentPrompt: draft ? null : prompt.trim() || null,
        },
      });

      const assistantMessage: CopilotChatMessage = {
        id: `assistant-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`,
        role: "assistant",
        content: response.reply,
        suggestedAction: response.suggestedAction ?? null,
        suggestedActionKind: response.suggestedActionKind ?? null,
        createdAt: new Date().toISOString(),
      };

      appendChatMessages([userMessage, assistantMessage]);
    } catch (err) {
      setChatError(extractFriendlyError(err));
    }
  };

  const handleApplySuggestedAction = (
    actionText: string,
    kind: "Prompt" | "Refine"
  ) => {
    if (kind === "Refine" && draft) {
      void handleRefine(actionText);
      return;
    }

    const existing = prompt.trim();
    const updatedPrompt = existing
      ? `${existing}\n\nNote: ${actionText}`.slice(0, 1500)
      : actionText.slice(0, 1500);
    setPrompt(updatedPrompt);
  };

  const handleRetryLastFailed = () => {
    if (lastRefineInstruction && draft) {
      handleRefine(lastRefineInstruction);
      return;
    }
    if (lastRequest) {
      handleGenerate(lastRequest);
      return;
    }
    if (prompt.trim().length >= 10) {
      handleGenerate({ prompt: prompt.trim() });
    }
  };

  const isGeneratingOrRefining =
    generateMutation.isPending || refineMutation.isPending;

  return (
    <Container maxWidth="lg" sx={{ pb: 6 }} className="animate-fade-in">
      <Stack spacing={3}>
        <BreadcrumbsBar
          items={[
            { label: "My Trips", to: "/trips" },
            { label: "AI Expedition Copilot" },
          ]}
        />

        <Stack
          direction={{ xs: "column", sm: "row" }}
          spacing={2}
          sx={{
            justifyContent: "space-between",
            alignItems: { xs: "flex-start", sm: "center" },
          }}
        >
          <Stack direction="row" spacing={1.5} sx={{ alignItems: "center" }}>
            <Box
              sx={{
                width: 46,
                height: 46,
                borderRadius: 2.5,
                bgcolor: "rgba(99, 102, 241, 0.16)",
                border: "1px solid rgba(99, 102, 241, 0.35)",
                color: "#818cf8",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <AutoAwesomeIcon />
            </Box>
            <Box>
              <Typography
                variant="h4"
                sx={{
                  fontFamily: '"Outfit", sans-serif',
                  fontWeight: 800,
                  letterSpacing: "-0.02em",
                }}
              >
                AI Expedition Copilot
              </Typography>
              <Typography variant="body2" sx={{ color: "text.secondary" }}>
                AI interprets intent; RidePlanner owns routes, places, and fuel truth.
              </Typography>
            </Box>
          </Stack>
        </Stack>

        {errorMessage && (
          <Paper
            role="alert"
            className="neo-inset"
            sx={{
              p: 2.5,
              borderRadius: 2.5,
              bgcolor: (theme) =>
                theme.palette.mode === "dark"
                  ? "rgba(239, 68, 68, 0.08)"
                  : "rgba(239, 68, 68, 0.05)",
              border: "1px solid",
              borderColor: "error.main",
            }}
          >
            <Stack
              direction={{ xs: "column", sm: "row" }}
              spacing={2}
              sx={{
                justifyContent: "space-between",
                alignItems: { xs: "flex-start", sm: "center" },
              }}
            >
              <Stack direction="row" spacing={1.5} sx={{ alignItems: "center" }}>
                <WarningAmberRoundedIcon color="error" />
                <Box>
                  <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                    Copilot Notice
                  </Typography>
                  <Typography variant="body2" sx={{ color: "text.secondary" }}>
                    {errorMessage}
                  </Typography>
                </Box>
              </Stack>

              <Stack direction="row" spacing={1}>
                {errorCanRetry && (
                  <Button
                    variant="contained"
                    size="small"
                    startIcon={<RefreshIcon />}
                    onClick={handleRetryLastFailed}
                    sx={{ textTransform: "none", fontWeight: 700 }}
                  >
                    Try Again
                  </Button>
                )}
                <Button
                  variant="outlined"
                  size="small"
                  startIcon={<EditNoteIcon />}
                  onClick={handleSwitchToManual}
                  sx={{ textTransform: "none", fontWeight: 700 }}
                >
                  Create Manually Instead
                </Button>
              </Stack>
            </Stack>
          </Paper>
        )}

        {isGeneratingOrRefining ? (
          <CopilotLoadingStepper
            mode={refineMutation.isPending ? "refine" : "generate"}
            onCancel={handleCancelActiveRequest}
          />
        ) : draft ? (
          <CopilotDraftReview
            draft={draft}
            onUpdateDraft={updateDraft}
            onRefine={handleRefine}
            onApprove={handleApprove}
            onDiscard={discardDraft}
            onSwitchToManual={handleSwitchToManual}
            isRefining={refineMutation.isPending}
            isApproving={approveMutation.isPending}
          />
        ) : (
          <CopilotPromptPanel
            prompt={prompt}
            onPromptChange={setPrompt}
            onSubmit={handleGenerate}
            onSwitchToManual={handleSwitchToManual}
            isCopilotEnabled={isCopilotEnabled}
            isStatusLoading={isStatusLoading}
            isSubmitting={generateMutation.isPending}
            defaultCurrencyCode={profile?.preferredCurrencyCode ?? "INR"}
            defaultVehicleName={profile?.defaultVehicleName}
            defaultMileage={profile?.defaultFuelEfficiencyKmPerLitre}
          />
        )}

        {!isGeneratingOrRefining && (
          <CopilotAdvisoryChat
            messages={chatMessages}
            draft={draft}
            isCopilotEnabled={isCopilotEnabled}
            isSending={discussMutation.isPending}
            isBusyWithDraft={
              generateMutation.isPending ||
              refineMutation.isPending ||
              approveMutation.isPending
            }
            chatError={chatError}
            onSendMessage={handleDiscuss}
            onApplySuggestedAction={handleApplySuggestedAction}
            onClearChat={clearChat}
          />
        )}
      </Stack>
    </Container>
  );
}
