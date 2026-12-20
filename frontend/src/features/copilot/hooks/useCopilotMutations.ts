import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";

import { tripKeys } from "@/features/trips/api/tripKeys";

import * as copilotApi from "../api/copilotApi";
import type {
  ApproveExpeditionDraftRequest,
  DiscussExpeditionRequest,
  GenerateExpeditionDraftRequest,
  RefineExpeditionDraftRequest,
} from "../types/copilot";

export function useGenerateExpeditionDraft() {
  return useMutation({
    mutationFn: ({
      request,
      signal,
    }: {
      request: GenerateExpeditionDraftRequest;
      signal?: AbortSignal;
    }) => copilotApi.generateExpeditionDraft(request, signal),
  });
}

export function useRefineExpeditionDraft() {
  return useMutation({
    mutationFn: ({
      request,
      signal,
    }: {
      request: RefineExpeditionDraftRequest;
      signal?: AbortSignal;
    }) => copilotApi.refineExpeditionDraft(request, signal),
    onSuccess: () => {
      toast.success("Expedition draft refined.");
    },
  });
}

export function useApproveExpeditionDraft() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({
      request,
      signal,
    }: {
      request: ApproveExpeditionDraftRequest;
      signal?: AbortSignal;
    }) => copilotApi.approveExpeditionDraft(request, signal),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: tripKeys.all });
      toast.success("Expedition created! Welcome to your cockpit.");
    },
  });
}

export function useDiscussExpeditionPlan() {
  return useMutation({
    mutationFn: ({
      request,
      signal,
    }: {
      request: DiscussExpeditionRequest;
      signal?: AbortSignal;
    }) => copilotApi.discussExpeditionPlan(request, signal),
  });
}
