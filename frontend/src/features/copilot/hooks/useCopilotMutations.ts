import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";

import { accommodationKeys } from "@/features/accommodations/api/accommodationKeys";
import { budgetKeys } from "@/features/budget/api/budgetKeys";
import { checklistKeys } from "@/features/checklist/api/checklistKeys";
import { readinessKeys } from "@/features/readiness/api/readinessKeys";
import { summaryKeys } from "@/features/summary/api/summaryKeys";
import { tripKeys } from "@/features/trips/api/tripKeys";
import { tripStopKeys } from "@/features/tripStops/api/tripStopKeys";

import * as copilotApi from "../api/copilotApi";
import type {
  ApplyProposedTripEditsRequest,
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

export function useApplyProposedTripEdits() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({
      tripId,
      request,
      signal,
    }: {
      tripId: string;
      request: ApplyProposedTripEditsRequest;
      signal?: AbortSignal;
    }) => copilotApi.applyProposedTripEdits(tripId, request, signal),
    onSuccess: (result) => {
      queryClient.invalidateQueries({ queryKey: tripKeys.all });
      queryClient.invalidateQueries({ queryKey: tripKeys.detail(result.tripId) });
      queryClient.invalidateQueries({ queryKey: tripStopKeys.all(result.tripId) });
      queryClient.invalidateQueries({ queryKey: accommodationKeys.all(result.tripId) });
      queryClient.invalidateQueries({ queryKey: budgetKeys.detail(result.tripId) });
      queryClient.invalidateQueries({ queryKey: checklistKeys.detail(result.tripId) });
      queryClient.invalidateQueries({ queryKey: readinessKeys.tripReadiness(result.tripId) });
      queryClient.invalidateQueries({ queryKey: summaryKeys.tripSummary(result.tripId) });
      toast.success("Approved Copilot edits applied to your expedition!");
    },
  });
}
