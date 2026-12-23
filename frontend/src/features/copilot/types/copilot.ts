import type { AccommodationType } from "@/features/accommodations/types/accommodation";

export type DraftStopCategory =
  | "Destination"
  | "Hotel"
  | "Fuel"
  | "Food"
  | "Break"
  | "Attraction"
  | "Checkpoint";

export type PlaceResolutionStatus = "Resolved" | "Ambiguous" | "Unresolved";

export type OverallResolutionStatus = "Resolved" | "Partial" | "Unresolved";

export type FuelContextStatus =
  | "PendingRoute"
  | "PendingVehicleProfile"
  | "Computed";

export type NonFuelBudgetCategory =
  | "Accommodation"
  | "Food"
  | "TollsAndPermits"
  | "Miscellaneous";

export interface VerifiedPlaceDto {
  placeId: string;
  displayName: string;
  formattedAddress: string;
  latitude: number;
  longitude: number;
}

export interface DraftMetadataDto {
  name: string;
  description: string | null;
  startDate: string;
  endDate: string;
  currencyCode: string;
  travelStyle: string | null;
}

export interface DraftStopDto {
  draftStopKey: string;
  sequence: number;
  dayNumber: number;
  name: string;
  searchQuery: string;
  approximateLocation: string | null;
  category: DraftStopCategory;
  arrivalDate: string;
  departureDate: string;
  notes: string | null;
  resolutionStatus: PlaceResolutionStatus;
  resolvedPlace: VerifiedPlaceDto | null;
  candidatePlaces: VerifiedPlaceDto[];
  insertAfterDisplayOrder?: number | null;
}

export interface DraftAccommodationDto {
  draftAccommodationKey: string;
  linkedDraftStopKey: string;
  name: string;
  type: AccommodationType;
  checkInDate: string;
  checkOutDate: string;
  estimatedCost: number;
  bookingNotes: string | null;
}

export interface DraftBudgetEstimateDto {
  category: NonFuelBudgetCategory;
  name: string;
  estimatedAmount: number;
}

export interface DraftBudgetAllocationsDto {
  targetBudget: number | null;
  nonFuelEstimates: DraftBudgetEstimateDto[];
}

export interface DraftFuelContextDto {
  status: FuelContextStatus;
  authoritativeRouteDistanceKm: number | null;
  vehicleMileageKmPerLitre: number | null;
  fuelPricePerLitre: number | null;
  estimatedFuelLitres: number | null;
  estimatedFuelCost: number | null;
  notes: string | null;
}

export interface DraftChecklistItemDto {
  title: string;
  isRequired: boolean;
}

export interface DraftChecklistCategoryDto {
  name: string;
  items: DraftChecklistItemDto[];
}

export interface DraftChecklistDto {
  categories: DraftChecklistCategoryDto[];
}

export interface DraftResolutionSummaryDto {
  overall: OverallResolutionStatus;
  resolvedStopCount: number;
  ambiguousStopCount: number;
  unresolvedStopCount: number;
}

export interface DraftWarningDto {
  code: string;
  targetKey: string | null;
  message: string;
}

export interface ExpeditionDraftDto {
  schemaVersion: string;
  draftId: string;
  revision: number;
  metadata: DraftMetadataDto;
  stops: DraftStopDto[];
  accommodations: DraftAccommodationDto[];
  budgetAllocations: DraftBudgetAllocationsDto;
  fuelContext: DraftFuelContextDto;
  checklist: DraftChecklistDto;
  resolutionStatus: DraftResolutionSummaryDto;
  warnings: DraftWarningDto[];
}

export interface GenerateExpeditionDraftRequest {
  prompt: string;
  preferredStartDate?: string | null;
  targetBudget?: number | null;
  vehicleMileageKmPerLitre?: number | null;
  fuelPricePerLitre?: number | null;
}

export interface RefineExpeditionDraftRequest {
  currentDraft: ExpeditionDraftDto;
  instruction: string;
}

export interface ApproveExpeditionDraftRequest {
  approvalRequestId: string;
  draft: ExpeditionDraftDto;
}

export interface CopilotStatusResponse {
  enabled: boolean;
}

export type CopilotChatRole = "user" | "assistant";

export interface CopilotChatTurnDto {
  role: CopilotChatRole;
  content: string;
}

export interface ProposedTripMetadataEditDto {
  updatedName?: string | null;
  updatedDescription?: string | null;
  updatedStartDate?: string | null;
  updatedEndDate?: string | null;
}

export interface ProposedChecklistItemDto {
  categoryName: string;
  title: string;
  isRequired: boolean;
}

export interface ProposedStopOrderItemDto {
  stopId: string;
  name: string;
  newDisplayOrder: number;
}

export interface ProposedStopUpdateDto {
  stopId: string;
  originalName: string;
  updatedName?: string | null;
  updatedCategory?: DraftStopCategory | null;
  updatedArrivalDate?: string | null;
  updatedDepartureDate?: string | null;
  updatedNotes?: string | null;
  newLocationQuery?: string | null;
  resolutionStatus: PlaceResolutionStatus;
  resolvedPlace?: VerifiedPlaceDto | null;
  candidatePlaces?: VerifiedPlaceDto[] | null;
}

export interface ProposedStopRemovalDto {
  stopId: string;
  name: string;
  reason?: string | null;
  hasLinkedAccommodation: boolean;
  linkedAccommodationSummary?: string | null;
}

export interface ProposedBudgetEstimateUpdateDto {
  estimateId: string;
  category: NonFuelBudgetCategory;
  originalName: string;
  updatedName?: string | null;
  updatedAmount?: number | null;
}

export interface ProposedBudgetEstimateRemovalDto {
  estimateId: string;
  category: NonFuelBudgetCategory;
  name: string;
  estimatedAmount: number;
}

export interface ProposedChecklistItemRemovalDto {
  itemId: string;
  categoryName: string;
  title: string;
}

export interface ProposedAccommodationAddDto {
  tripStopId?: string | null;
  linkedDraftStopKey?: string | null;
  targetStopName: string;
  type: AccommodationType;
  checkInDate: string;
  checkOutDate: string;
  estimatedCost: number;
  bookingNotes?: string | null;
}

export interface ProposedTripEditsDto {
  tripId: string;
  summary: string;
  metadataUpdate?: ProposedTripMetadataEditDto | null;
  stopsToAdd?: DraftStopDto[] | null;
  nonFuelEstimatesToAdd?: DraftBudgetEstimateDto[] | null;
  checklistItemsToAdd?: ProposedChecklistItemDto[] | null;
  reorderedStops?: ProposedStopOrderItemDto[] | null;
  stopsToUpdate?: ProposedStopUpdateDto[] | null;
  stopsToRemove?: ProposedStopRemovalDto[] | null;
  budgetEstimatesToUpdate?: ProposedBudgetEstimateUpdateDto[] | null;
  budgetEstimatesToRemove?: ProposedBudgetEstimateRemovalDto[] | null;
  checklistItemsToRemove?: ProposedChecklistItemRemovalDto[] | null;
  accommodationsToAdd?: ProposedAccommodationAddDto[] | null;
}

export interface ApplyProposedTripEditsRequest {
  proposedEdits: ProposedTripEditsDto;
}

export interface ApplyProposedTripEditsResponse {
  tripId: string;
  metadataUpdated: boolean;
  stopsAddedCount: number;
  budgetEstimatesAddedCount: number;
  checklistItemsAddedCount: number;
  stopsReorderedCount?: number;
  stopsUpdatedCount?: number;
  stopsRemovedCount?: number;
  budgetEstimatesUpdatedCount?: number;
  budgetEstimatesRemovedCount?: number;
  checklistItemsRemovedCount?: number;
  accommodationsAddedCount?: number;
  routeChanged?: boolean;
  updatedRouteDistanceKm?: number | null;
}

export interface CopilotChatMessage {
  id: string;
  role: CopilotChatRole;
  content: string;
  suggestedAction?: string | null;
  suggestedActionKind?: "Prompt" | "Refine" | null;
  proposedEdits?: ProposedTripEditsDto | null;
  editsApplied?: boolean;
  createdAt: string;
}

export interface DiscussExpeditionRequest {
  message: string;
  history: CopilotChatTurnDto[];
  currentDraft?: ExpeditionDraftDto | null;
  currentPrompt?: string | null;
  tripId?: string | null;
}

export interface DiscussExpeditionResponse {
  reply: string;
  suggestedAction?: string | null;
  suggestedActionKind?: "Prompt" | "Refine" | null;
  proposedEdits?: ProposedTripEditsDto | null;
}

export interface CopilotSessionSnapshot {
  prompt: string;
  draft: ExpeditionDraftDto | null;
  approvalRequestId: string | null;
  chatMessages?: CopilotChatMessage[];
  updatedAt: string;
}
