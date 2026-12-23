using System.Text.Json;

namespace RidePlanner.Infrastructure.Copilot;

/// <summary>
/// Builds the strict JSON Schema supplied to Gemini Interactions API response_format.
/// Location fields are strictly intent-only (no PlaceId, formattedAddress, or coordinates)
/// and budget categories strictly exclude Fuel.
/// </summary>
internal static class GeminiInteractionsSchemaBuilder
{
    private static readonly JsonElement DraftSchema = BuildSchemaElement();
    private static readonly JsonElement AdvisoryChatSchema = BuildAdvisoryChatSchemaElement();

    public static JsonElement GetDraftSchema() => DraftSchema;

    public static JsonElement GetAdvisoryChatSchema() => AdvisoryChatSchema;

    private static JsonElement BuildSchemaElement()
    {
        var schema = new
        {
            type = "object",
            properties = new
            {
                metadata = new
                {
                    type = "object",
                    properties = new
                    {
                        name = new { type = "string", description = "Short expedition title, 3-100 characters." },
                        description = new { type = "string", description = "Concise overview, max 500 characters." },
                        startDate = new { type = "string", description = "ISO date YYYY-MM-DD." },
                        endDate = new { type = "string", description = "ISO date YYYY-MM-DD (>= startDate)." },
                        travelStyle = new { type = "string", description = "e.g. AdventureMotorcycle, CoastalTour, FamilyRoadTrip." }
                    },
                    required = new[] { "name", "description", "startDate", "endDate" }
                },
                stops = new
                {
                    type = "array",
                    description = "Ordered itinerary stops (1 to 25).",
                    items = new
                    {
                        type = "object",
                        properties = new
                        {
                            draftStopKey = new { type = "string", description = "Stable short key like stop-1, stop-2." },
                            sequence = new { type = "integer", description = "1-based contiguous sequence." },
                            dayNumber = new { type = "integer", description = "1-based trip day number." },
                            name = new { type = "string", description = "Display name of the stop, max 100 chars." },
                            searchQuery = new { type = "string", description = "Specific Google Places search query, e.g. 'Manali Mall Road, Himachal Pradesh, India'." },
                            approximateLocation = new { type = "string", description = "Region/city/state context." },
                            category = new
                            {
                                type = "string",
                                @enum = new[] { "Destination", "Hotel", "Fuel", "Food", "Break", "Attraction", "Checkpoint" }
                            },
                            arrivalDate = new { type = "string", description = "ISO date YYYY-MM-DD within trip bounds." },
                            departureDate = new { type = "string", description = "ISO date YYYY-MM-DD (>= arrivalDate)." },
                            notes = new { type = "string", description = "Rider notes, max 500 chars." }
                        },
                        required = new[]
                        {
                            "draftStopKey",
                            "sequence",
                            "dayNumber",
                            "name",
                            "searchQuery",
                            "approximateLocation",
                            "category",
                            "arrivalDate",
                            "departureDate"
                        }
                    }
                },
                accommodations = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        properties = new
                        {
                            draftAccommodationKey = new { type = "string" },
                            linkedDraftStopKey = new { type = "string", description = "Must match a draftStopKey from stops." },
                            name = new { type = "string" },
                            type = new
                            {
                                type = "string",
                                @enum = new[] { "Hotel", "Hostel", "Homestay", "Resort", "Campsite", "Other" }
                            },
                            checkInDate = new { type = "string" },
                            checkOutDate = new { type = "string" },
                            estimatedCost = new { type = "number" },
                            bookingNotes = new { type = "string" }
                        },
                        required = new[]
                        {
                            "draftAccommodationKey",
                            "linkedDraftStopKey",
                            "name",
                            "type",
                            "checkInDate",
                            "checkOutDate",
                            "estimatedCost"
                        }
                    }
                },
                budgetAllocations = new
                {
                    type = "object",
                    properties = new
                    {
                        targetBudget = new { type = "number" },
                        nonFuelEstimates = new
                        {
                            type = "array",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    category = new
                                    {
                                        type = "string",
                                        @enum = new[] { "Accommodation", "Food", "TollsAndPermits", "Miscellaneous" }
                                    },
                                    name = new { type = "string" },
                                    estimatedAmount = new { type = "number" }
                                },
                                required = new[] { "category", "name", "estimatedAmount" }
                            }
                        }
                    },
                    required = new[] { "nonFuelEstimates" }
                },
                checklist = new
                {
                    type = "object",
                    properties = new
                    {
                        categories = new
                        {
                            type = "array",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    name = new { type = "string" },
                                    items = new
                                    {
                                        type = "array",
                                        items = new
                                        {
                                            type = "object",
                                            properties = new
                                            {
                                                title = new { type = "string" },
                                                isRequired = new { type = "boolean" }
                                            },
                                            required = new[] { "title", "isRequired" }
                                        }
                                    }
                                },
                                required = new[] { "name", "items" }
                            }
                        }
                    },
                    required = new[] { "categories" }
                }
            },
            required = new[] { "metadata", "stops", "accommodations", "budgetAllocations", "checklist" }
        };

        return JsonSerializer.SerializeToElement(schema);
    }

    private static JsonElement BuildAdvisoryChatSchemaElement()
    {
        var schema = new
        {
            type = "object",
            properties = new
            {
                reply = new
                {
                    type = "string",
                    description = "Concise, helpful, realistic expedition planning advice tailored to the rider."
                },
                suggestedAction = new
                {
                    type = "string",
                    description = "Optional single actionable prompt or refinement instruction the rider can apply with one click, or empty string if no change is needed."
                },
                suggestedActionKind = new
                {
                    type = "string",
                    @enum = new[] { "Prompt", "Refine", "None" }
                },
                proposedEdits = new
                {
                    type = "object",
                    description = "Optional structured edits for an already-saved trip when the rider asks to modify dates, add stops, add budget items, or add checklist items. Omit or leave arrays empty when purely answering a question or when no saved trip is loaded.",
                    properties = new
                    {
                        summary = new { type = "string", description = "Short 1-line summary of the proposed changes." },
                        metadataUpdate = new
                        {
                            type = "object",
                            properties = new
                            {
                                updatedName = new { type = "string" },
                                updatedDescription = new { type = "string" },
                                updatedStartDate = new { type = "string", description = "ISO date YYYY-MM-DD or empty string." },
                                updatedEndDate = new { type = "string", description = "ISO date YYYY-MM-DD or empty string." }
                            }
                        },
                        stopsToAdd = new
                        {
                            type = "array",
                            description = "New stops to append (max 5). Intent fields only — NEVER invent PlaceIds or coordinates.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    draftStopKey = new { type = "string" },
                                    dayNumber = new { type = "integer" },
                                    name = new { type = "string" },
                                    searchQuery = new { type = "string" },
                                    approximateLocation = new { type = "string" },
                                    category = new
                                    {
                                        type = "string",
                                        @enum = new[] { "Destination", "Hotel", "Fuel", "Food", "Break", "Attraction", "Checkpoint" }
                                    },
                                    arrivalDate = new { type = "string" },
                                    departureDate = new { type = "string" },
                                    notes = new { type = "string" },
                                    insertAfterDisplayOrder = new
                                    {
                                        type = "integer",
                                        description = "0-based insertion point relative to existing stops (0 = before stop #1, 1 = right after stop #1, etc.) so intermediate/morning stops stay in chronological route order."
                                    }
                                },
                                required = new[] { "draftStopKey", "dayNumber", "name", "searchQuery", "category", "arrivalDate", "departureDate" }
                            }
                        },
                        reorderedStops = new
                        {
                            type = "array",
                            description = "Optional full reordered sequence of existing stops using their exact [id:...] UUIDs and 1-based newDisplayOrder.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    stopId = new { type = "string" },
                                    name = new { type = "string" },
                                    newDisplayOrder = new { type = "integer" }
                                },
                                required = new[] { "stopId", "name", "newDisplayOrder" }
                            }
                        },
                        nonFuelEstimatesToAdd = new
                        {
                            type = "array",
                            description = "New non-fuel budget estimates only (NEVER Fuel).",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    category = new
                                    {
                                        type = "string",
                                        @enum = new[] { "Accommodation", "Food", "TollsAndPermits", "Miscellaneous" }
                                    },
                                    name = new { type = "string" },
                                    estimatedAmount = new { type = "number" }
                                },
                                required = new[] { "category", "name", "estimatedAmount" }
                            }
                        },
                        checklistItemsToAdd = new
                        {
                            type = "array",
                            description = "New preparation checklist items to add.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    categoryName = new { type = "string", description = "Category e.g. Documents, Riding Gear, Bike & Emergency, Clothing." },
                                    title = new { type = "string" },
                                    isRequired = new { type = "boolean" }
                                },
                                required = new[] { "categoryName", "title", "isRequired" }
                            }
                        },
                        stopsToUpdate = new
                        {
                            type = "array",
                            description = "Updates to existing stops using their exact [id:...] UUID. Leave newLocationQuery empty unless changing the stop's physical location.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    stopId = new { type = "string" },
                                    updatedName = new { type = "string" },
                                    updatedCategory = new { type = "string", description = "Optional: Destination, Hotel, Fuel, Food, Break, Attraction, Checkpoint, or empty." },
                                    updatedArrivalDate = new { type = "string", description = "Optional YYYY-MM-DD or empty." },
                                    updatedDepartureDate = new { type = "string", description = "Optional YYYY-MM-DD or empty." },
                                    updatedNotes = new { type = "string" },
                                    newLocationQuery = new { type = "string", description = "Optional Google Places search query ONLY when relocating this stop." },
                                    approximateLocation = new { type = "string" }
                                },
                                required = new[] { "stopId" }
                            }
                        },
                        stopsToRemove = new
                        {
                            type = "array",
                            description = "Existing stops to delete using their exact [id:...] UUID.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    stopId = new { type = "string" },
                                    name = new { type = "string" },
                                    reason = new { type = "string" }
                                },
                                required = new[] { "stopId" }
                            }
                        },
                        budgetEstimatesToUpdate = new
                        {
                            type = "array",
                            description = "Updates to existing non-fuel budget estimates using their exact [estimateId:...] UUID (NEVER Fuel).",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    estimateId = new { type = "string" },
                                    updatedName = new { type = "string" },
                                    updatedAmount = new { type = "number" }
                                },
                                required = new[] { "estimateId" }
                            }
                        },
                        budgetEstimatesToRemove = new
                        {
                            type = "array",
                            description = "Existing non-fuel budget estimates to remove using their exact [estimateId:...] UUID (NEVER Fuel).",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    estimateId = new { type = "string" },
                                    name = new { type = "string" }
                                },
                                required = new[] { "estimateId" }
                            }
                        },
                        checklistItemsToRemove = new
                        {
                            type = "array",
                            description = "Existing checklist items to remove using their exact [itemId:...] UUID.",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    itemId = new { type = "string" },
                                    title = new { type = "string" }
                                },
                                required = new[] { "itemId" }
                            }
                        },
                        accommodationsToAdd = new
                        {
                            type = "array",
                            description = "New lodging linked either to an existing stop without a stay (tripStopId UUID) or a newly proposed stop (linkedDraftStopKey).",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    tripStopId = new { type = "string" },
                                    linkedDraftStopKey = new { type = "string" },
                                    type = new
                                    {
                                        type = "string",
                                        @enum = new[] { "Hotel", "Hostel", "Homestay", "Resort", "Campsite", "Other" }
                                    },
                                    checkInDate = new { type = "string" },
                                    checkOutDate = new { type = "string" },
                                    estimatedCost = new { type = "number" },
                                    bookingNotes = new { type = "string" }
                                },
                                required = new[] { "type", "checkInDate", "checkOutDate", "estimatedCost" }
                            }
                        }
                    }
                }
            },
            required = new[] { "reply", "suggestedActionKind" }
        };

        return JsonSerializer.SerializeToElement(schema);
    }
}
