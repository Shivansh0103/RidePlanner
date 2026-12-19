import { apiClient } from "@/api/axios";
import type { Trip } from "@/features/trips/types/trip";

import type {
  ApproveExpeditionDraftRequest,
  CopilotStatusResponse,
  ExpeditionDraftDto,
  GenerateExpeditionDraftRequest,
  RefineExpeditionDraftRequest,
} from "../types/copilot";

export const COPILOT_GENERATE_TIMEOUT_MS = 45000;
export const COPILOT_REFINE_TIMEOUT_MS = 45000;
export const COPILOT_APPROVE_TIMEOUT_MS = 25000;

export async function getCopilotStatus(): Promise<CopilotStatusResponse> {
  const response = await apiClient.get<CopilotStatusResponse>("/copilot/status");
  return response.data;
}

export async function generateExpeditionDraft(
  request: GenerateExpeditionDraftRequest,
  signal?: AbortSignal
): Promise<ExpeditionDraftDto> {
  const response = await apiClient.post<ExpeditionDraftDto>(
    "/copilot/drafts/generate",
    request,
    {
      timeout: COPILOT_GENERATE_TIMEOUT_MS,
      signal,
    }
  );
  return response.data;
}

export async function refineExpeditionDraft(
  request: RefineExpeditionDraftRequest,
  signal?: AbortSignal
): Promise<ExpeditionDraftDto> {
  const response = await apiClient.post<ExpeditionDraftDto>(
    "/copilot/drafts/refine",
    request,
    {
      timeout: COPILOT_REFINE_TIMEOUT_MS,
      signal,
    }
  );
  return response.data;
}

export async function approveExpeditionDraft(
  request: ApproveExpeditionDraftRequest,
  signal?: AbortSignal
): Promise<Trip> {
  const response = await apiClient.post<Trip>(
    "/copilot/drafts/approve",
    request,
    {
      timeout: COPILOT_APPROVE_TIMEOUT_MS,
      signal,
    }
  );
  return response.data;
}
