import { apiClient } from "@/api/axios";
import type { Trip } from "@/features/trips/types/trip";

import type {
  ApplyProposedTripEditsRequest,
  ApplyProposedTripEditsResponse,
  ApproveExpeditionDraftRequest,
  CopilotStatusResponse,
  DiscussExpeditionRequest,
  DiscussExpeditionResponse,
  ExpeditionDraftDto,
  GenerateExpeditionDraftRequest,
  RefineExpeditionDraftRequest,
} from "../types/copilot";

export const COPILOT_GENERATE_TIMEOUT_MS = 65000;
export const COPILOT_REFINE_TIMEOUT_MS = 65000;
export const COPILOT_DISCUSS_TIMEOUT_MS = 45000;
export const COPILOT_APPROVE_TIMEOUT_MS = 25000;
export const COPILOT_APPLY_EDITS_TIMEOUT_MS = 25000;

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

export async function discussExpeditionPlan(
  request: DiscussExpeditionRequest,
  signal?: AbortSignal
): Promise<DiscussExpeditionResponse> {
  const response = await apiClient.post<DiscussExpeditionResponse>(
    "/copilot/discuss",
    request,
    {
      timeout: COPILOT_DISCUSS_TIMEOUT_MS,
      signal,
    }
  );
  return response.data;
}

export async function applyProposedTripEdits(
  tripId: string,
  request: ApplyProposedTripEditsRequest,
  signal?: AbortSignal
): Promise<ApplyProposedTripEditsResponse> {
  const response = await apiClient.post<ApplyProposedTripEditsResponse>(
    `/copilot/trips/${tripId}/apply-edits`,
    request,
    {
      timeout: COPILOT_APPLY_EDITS_TIMEOUT_MS,
      signal,
    }
  );
  return response.data;
}
