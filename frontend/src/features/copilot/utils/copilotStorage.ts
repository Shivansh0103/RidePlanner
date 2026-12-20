import { COPILOT_SCHEMA_VERSION } from "../schemas/copilotSchemas";
import type { CopilotChatMessage, CopilotSessionSnapshot } from "../types/copilot";

export const COPILOT_SESSION_STORAGE_KEY = "rideplanner_copilot_session_v1";

export function loadCopilotSession(): CopilotSessionSnapshot | null {
  try {
    const raw = sessionStorage.getItem(COPILOT_SESSION_STORAGE_KEY);
    if (!raw) {
      return null;
    }

    const parsed = JSON.parse(raw) as Partial<CopilotSessionSnapshot>;
    if (typeof parsed !== "object" || parsed === null) {
      return null;
    }

    const prompt = typeof parsed.prompt === "string" ? parsed.prompt : "";
    const draft =
      parsed.draft &&
      typeof parsed.draft === "object" &&
      parsed.draft.schemaVersion === COPILOT_SCHEMA_VERSION
        ? parsed.draft
        : null;

    const approvalRequestId =
      typeof parsed.approvalRequestId === "string" && parsed.approvalRequestId.length > 0
        ? parsed.approvalRequestId
        : null;

    const chatMessages: CopilotChatMessage[] = Array.isArray(parsed.chatMessages)
      ? parsed.chatMessages.filter(
          (m): m is CopilotChatMessage =>
            typeof m === "object" &&
            m !== null &&
            (m.role === "user" || m.role === "assistant") &&
            typeof m.content === "string" &&
            typeof m.id === "string"
        )
      : [];

    return {
      prompt,
      draft,
      approvalRequestId,
      chatMessages,
      updatedAt:
        typeof parsed.updatedAt === "string"
          ? parsed.updatedAt
          : new Date().toISOString(),
    };
  } catch {
    return null;
  }
}

export function saveCopilotSession(snapshot: CopilotSessionSnapshot): void {
  try {
    sessionStorage.setItem(COPILOT_SESSION_STORAGE_KEY, JSON.stringify(snapshot));
  } catch {
    // Ignore storage quota or restricted-mode errors gracefully.
  }
}

export function clearCopilotSession(): void {
  try {
    sessionStorage.removeItem(COPILOT_SESSION_STORAGE_KEY);
  } catch {
    // Ignore storage access errors gracefully.
  }
}
