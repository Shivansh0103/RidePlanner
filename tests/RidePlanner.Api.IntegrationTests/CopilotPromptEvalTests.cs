using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Domain.Enums;
using RidePlanner.Infrastructure.Copilot;

namespace RidePlanner.Api.IntegrationTests;

/// <summary>
/// Deterministic offline evaluation fixtures covering real-world Gemini output quirks
/// (markdown fences, loop trips, leaked Fuel estimates, inverted dates, positional stops,
/// invalid UUIDs, enum mismatches, and plain-prose fallbacks).
/// </summary>
public class CopilotPromptEvalTests
{
    private static AiPersistedTripContext SampleSavedTrip()
    {
        var stop1Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var stop2Id = Guid.Parse("22222222-2222-2222-2222-222222222222");
        return new AiPersistedTripContext(
            TripId: Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Name: "Delhi Jaipur Weekend Loop",
            Status: TripStatus.Planning,
            StartDate: new DateOnly(2026, 12, 26),
            EndDate: new DateOnly(2026, 12, 27),
            Description: "Weekend motorcycle loop.",
            Stops:
            [
                new AiPersistedTripStopContext(stop1Id, 1, "India Gate Start", TripStopCategory.Checkpoint, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), "New Delhi, India"),
                new AiPersistedTripStopContext(stop2Id, 2, "Jaipur Base", TripStopCategory.Hotel, new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 27), "Jaipur, Rajasthan, India")
            ],
            AccommodationNames: [],
            Budget: new AiPersistedTripBudgetContext(10000m, 2000m, 0m),
            Checklist: new AiPersistedTripChecklistContext(2, 0, 2));
    }

    [Fact]
    public void DraftParser_AcceptsMarkdownFencedLoopTripWithDistinctReturnKey()
    {
        const string fencedLoopJson = """
            ```json
            {
              "metadata": {
                "name": "Delhi to Jaipur Weekend Loop",
                "description": "Round-trip motorcycle ride over NH-48.",
                "startDate": "2026-12-26",
                "endDate": "2026-12-27",
                "travelStyle": "AdventureMotorcycle"
              },
              "stops": [
                {
                  "draftStopKey": "stop-start",
                  "sequence": 1,
                  "dayNumber": 1,
                  "name": "New Delhi Departure",
                  "searchQuery": "India Gate, New Delhi, India",
                  "approximateLocation": "New Delhi, India",
                  "category": "Checkpoint",
                  "arrivalDate": "2026-12-26",
                  "departureDate": "2026-12-26",
                  "notes": "Roll out at 6:00 AM."
                },
                {
                  "draftStopKey": "stop-jaipur",
                  "sequence": 2,
                  "dayNumber": 1,
                  "name": "Jaipur Overnight",
                  "searchQuery": "MI Road, Jaipur, Rajasthan, India",
                  "approximateLocation": "Jaipur, Rajasthan",
                  "category": "Hotel",
                  "arrivalDate": "2026-12-26",
                  "departureDate": "2026-12-27",
                  "notes": "Evening ride to Nahargarh Fort."
                },
                {
                  "draftStopKey": "stop-return",
                  "sequence": 3,
                  "dayNumber": 2,
                  "name": "New Delhi Return",
                  "searchQuery": "India Gate, New Delhi, India",
                  "approximateLocation": "New Delhi, India",
                  "category": "Destination",
                  "arrivalDate": "2026-12-27",
                  "departureDate": "2026-12-27",
                  "notes": "Wrap up by late afternoon."
                }
              ],
              "budgetAllocations": {
                "targetBudget": 12000,
                "nonFuelEstimates": [
                  { "category": "Food", "name": "Highway Meals", "estimatedAmount": 2500 },
                  { "category": "TollsAndPermits", "name": "NH-48 Tolls", "estimatedAmount": 400 }
                ]
              }
            }
            ```
            """;

        var ok = GeminiExpeditionDraftGenerator.TryParseAndValidateRawDraft(fencedLoopJson, out var draft, out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.NotNull(draft);
        Assert.Equal(3, draft!.Stops.Count);
        Assert.Equal("stop-return", draft.Stops[2].DraftStopKey);
    }

    [Fact]
    public void DraftParser_RejectsLeakedFuelCategoryAndInvertedStopDates()
    {
        const string badDraftJson = """
            {
              "metadata": {
                "name": "Bad Draft Test",
                "startDate": "2026-12-26",
                "endDate": "2026-12-27"
              },
              "stops": [
                {
                  "draftStopKey": "stop-1",
                  "sequence": 1,
                  "dayNumber": 1,
                  "name": "Inverted Dates Stop",
                  "searchQuery": "Neemrana Fort, Rajasthan, India",
                  "category": "Attraction",
                  "arrivalDate": "2026-12-27",
                  "departureDate": "2026-12-26"
                }
              ],
              "budgetAllocations": {
                "nonFuelEstimates": [
                  { "category": "Fuel", "name": "Petrol Estimate", "estimatedAmount": 1800 }
                ]
              }
            }
            """;

        var ok = GeminiExpeditionDraftGenerator.TryParseAndValidateRawDraft(badDraftJson, out _, out var errors);

        Assert.False(ok);
        Assert.Contains(errors, e => e.Contains("departureDate", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("Fuel", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AdvisoryParser_PreservesPositionalInsertions_CoercesFuel_AndDropsInvalidIdsAndStayEnums()
    {
        const string advisoryJson = """
            {
              "reply": "I inserted breakfast right after departure and added a campsite option.",
              "suggestedAction": "",
              "suggestedActionKind": "None",
              "proposedEdits": {
                "summary": "Insert breakfast, add campsite, and tidy stops",
                "stopsToAdd": [
                  {
                    "draftStopKey": "breakfast-1",
                    "dayNumber": 1,
                    "name": "Neemrana Breakfast",
                    "searchQuery": "Highway King Neemrana, NH-48, Rajasthan, India",
                    "category": "Food",
                    "arrivalDate": "2026-12-26",
                    "departureDate": "2026-12-26",
                    "insertAfterDisplayOrder": 1
                  },
                  {
                    "draftStopKey": "early-fuel",
                    "dayNumber": 1,
                    "name": "Early Meetup",
                    "searchQuery": "Dhaula Kuan, New Delhi, India",
                    "category": "Checkpoint",
                    "arrivalDate": "2026-12-26",
                    "departureDate": "2026-12-26",
                    "insertAfterDisplayOrder": 0
                  }
                ],
                "reorderedStops": [
                  { "stopId": "not-a-guid", "name": "Hallucinated Stop", "newDisplayOrder": 1 },
                  { "stopId": "22222222-2222-2222-2222-222222222222", "name": "Jaipur Base", "newDisplayOrder": 1 }
                ],
                "stopsToRemove": [
                  { "stopId": "bad-uuid", "name": "Ghost Stop" }
                ],
                "nonFuelEstimatesToAdd": [
                  { "category": "Fuel", "name": "Leaked Fuel", "estimatedAmount": 900 }
                ],
                "accommodationsToAdd": [
                  {
                    "tripStopId": "22222222-2222-2222-2222-222222222222",
                    "type": "Campsite",
                    "checkInDate": "2026-12-26",
                    "checkOutDate": "2026-12-27",
                    "estimatedCost": 1500
                  },
                  {
                    "tripStopId": "22222222-2222-2222-2222-222222222222",
                    "type": "AirbnbInvalid",
                    "checkInDate": "2026-12-26",
                    "checkOutDate": "2026-12-27",
                    "estimatedCost": 2500
                  }
                ]
              }
            }
            """;

        var (reply, suggestedAction, suggestedKind, rawEdits) = GeminiExpeditionDraftGenerator.ParseAdvisoryReply(
            advisoryJson,
            hasCurrentDraft: false,
            persistedTrip: SampleSavedTrip());

        Assert.Contains("inserted breakfast", reply);
        Assert.Null(suggestedAction);
        Assert.Null(suggestedKind);
        Assert.NotNull(rawEdits);
        Assert.Equal(1, rawEdits!.StopsToAdd[0].InsertAfterDisplayOrder);
        Assert.Equal(0, rawEdits.StopsToAdd[1].InsertAfterDisplayOrder);
        Assert.Single(rawEdits.ReorderedStops!);
        Assert.Equal(Guid.Parse("22222222-2222-2222-2222-222222222222"), rawEdits.ReorderedStops![0].StopId);
        Assert.Null(rawEdits.StopsToRemove);
        // Fuel category from AI is coerced away from Fuel
        Assert.Equal(BudgetCategoryType.Miscellaneous, rawEdits.NonFuelEstimatesToAdd[0].Category);
        // Only valid RidePlanner AccommodationType ("Campsite") survives
        Assert.Single(rawEdits.AccommodationsToAdd!);
        Assert.Equal(AccommodationType.Campsite, rawEdits.AccommodationsToAdd![0].Type);
    }

    [Fact]
    public void AdvisoryParser_FallsBackGracefullyWhenModelReturnsPlainProse()
    {
        const string plainText = "Two days is comfortable for Delhi to Jaipur if you depart around 6 AM to beat NH-48 traffic.";

        var (reply, suggestedAction, suggestedKind, rawEdits) = GeminiExpeditionDraftGenerator.ParseAdvisoryReply(
            plainText,
            hasCurrentDraft: false,
            persistedTrip: SampleSavedTrip());

        Assert.Equal(plainText, reply);
        Assert.Null(suggestedAction);
        Assert.Null(suggestedKind);
        Assert.Null(rawEdits);
    }
}
