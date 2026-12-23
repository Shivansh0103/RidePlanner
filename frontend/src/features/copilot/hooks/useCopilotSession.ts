import { useCallback, useEffect, useState } from "react";

import type { CopilotChatMessage, ExpeditionDraftDto } from "../types/copilot";
import {
  clearCopilotSession,
  loadCopilotSession,
  saveCopilotSession,
} from "../utils/copilotStorage";

function createApprovalId(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

export function useCopilotSession(initialPromptFromRoute?: string) {
  const [state, setState] = useState<{
    prompt: string;
    draft: ExpeditionDraftDto | null;
    approvalRequestId: string | null;
    chatMessages: CopilotChatMessage[];
  }>(() => {
    const saved = loadCopilotSession();
    const routePrompt = initialPromptFromRoute?.trim() ?? "";

    return {
      prompt: routePrompt || saved?.prompt || "",
      draft: saved?.draft ?? null,
      approvalRequestId: saved?.approvalRequestId ?? (saved?.draft ? createApprovalId() : null),
      chatMessages: saved?.chatMessages ?? [],
    };
  });

  useEffect(() => {
    if (!state.prompt && !state.draft && state.chatMessages.length === 0) {
      return;
    }

    saveCopilotSession({
      prompt: state.prompt,
      draft: state.draft,
      approvalRequestId: state.approvalRequestId,
      chatMessages: state.chatMessages,
      updatedAt: new Date().toISOString(),
    });
  }, [state]);

  const setPrompt = useCallback((prompt: string) => {
    setState((prev) => ({
      ...prev,
      prompt,
    }));
  }, []);

  const setDraft = useCallback((draft: ExpeditionDraftDto | null) => {
    setState((prev) => ({
      ...prev,
      draft,
      approvalRequestId: draft ? createApprovalId() : null,
    }));
  }, []);

  const updateDraft = useCallback(
    (updater: (current: ExpeditionDraftDto) => ExpeditionDraftDto) => {
      setState((prev) => {
        if (!prev.draft) {
          return prev;
        }
        const nextDraft = updater(prev.draft);
        return {
          ...prev,
          draft: nextDraft,
          // Rotate approval idempotency key when user edits draft content,
          // while keeping it stable across retries/double-clicks of the same submission.
          approvalRequestId: createApprovalId(),
        };
      });
    },
    []
  );

  const appendChatMessages = useCallback((messages: CopilotChatMessage[]) => {
    setState((prev) => ({
      ...prev,
      chatMessages: [...prev.chatMessages, ...messages].slice(-16),
    }));
  }, []);

  const clearChat = useCallback(() => {
    setState((prev) => {
      const next = {
        ...prev,
        chatMessages: [] as CopilotChatMessage[],
      };
      if (!next.prompt && !next.draft) {
        clearCopilotSession();
      } else {
        saveCopilotSession({
          prompt: next.prompt,
          draft: next.draft,
          approvalRequestId: next.approvalRequestId,
          chatMessages: [],
          updatedAt: new Date().toISOString(),
        });
      }
      return next;
    });
  }, []);

  const discardDraft = useCallback(() => {
    setState((prev) => {
      const next = {
        ...prev,
        draft: null,
        approvalRequestId: null,
      };
      if (!next.prompt && next.chatMessages.length === 0) {
        clearCopilotSession();
      } else {
        saveCopilotSession({
          prompt: next.prompt,
          draft: null,
          approvalRequestId: null,
          chatMessages: next.chatMessages,
          updatedAt: new Date().toISOString(),
        });
      }
      return next;
    });
  }, []);

  const clearAll = useCallback(() => {
    clearCopilotSession();
    setState({
      prompt: "",
      draft: null,
      approvalRequestId: null,
      chatMessages: [],
    });
  }, []);

  return {
    prompt: state.prompt,
    draft: state.draft,
    approvalRequestId: state.approvalRequestId,
    chatMessages: state.chatMessages,
    setPrompt,
    setDraft,
    updateDraft,
    appendChatMessages,
    clearChat,
    discardDraft,
    clearAll,
  };
}
