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
                }
            },
            required = new[] { "reply", "suggestedActionKind" }
        };

        return JsonSerializer.SerializeToElement(schema);
    }
}
