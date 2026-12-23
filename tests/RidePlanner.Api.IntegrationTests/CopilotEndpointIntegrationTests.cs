using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RidePlanner.Api.Common;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Auth.DTOs;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Trips.DTOs;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Api.IntegrationTests;

public class CopilotEndpointIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly JsonSerializerOptions ApiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly CustomWebApplicationFactory _factory;

    public CopilotEndpointIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private sealed class FakeDraftGenerator : IExpeditionDraftGenerator, IExpeditionPlanAdvisor
    {
        public Func<AiDraftGenerationRequest, Task<AiDraftGenerationResult>>? GenerateOverride { get; set; }
        public Func<AiDraftRefinementRequest, Task<AiDraftGenerationResult>>? RefineOverride { get; set; }
        public Func<AiPlanDiscussionRequest, Task<AiPlanDiscussionResult>>? DiscussOverride { get; set; }

        public Task<AiDraftGenerationResult> GenerateAsync(
            AiDraftGenerationRequest request,
            CancellationToken cancellationToken = default)
        {
            if (GenerateOverride is not null)
            {
                return GenerateOverride(request);
            }

            var raw = new AiRawExpeditionDraft(
                new AiRawMetadata("Delhi to Manali Copilot Run", "Generated ride", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), "AdventureMotorcycle"),
                [
                    new AiRawStop("stop-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "New Delhi", TripStopCategory.Checkpoint, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), null),
                    new AiRawStop("stop-2", 2, 1, "Manali Base", "Manali, Himachal Pradesh", "Manali, HP", TripStopCategory.Hotel, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), null)
                ],
                [
                    new AiRawAccommodation("stay-1", "stop-2", "Manali Homestay", AccommodationType.Homestay, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 17), 3200m, null)
                ],
                new AiRawBudgetAllocations(15000m, [new AiRawBudgetEstimate(BudgetCategoryType.Food, "Meals", 2400m)]),
                new AiRawChecklist([new AiRawChecklistCategory("Gear", [new AiRawChecklistItem("Rain liner", true)])]));

            return Task.FromResult(new AiDraftGenerationResult(raw, "Gemini", "gemini-2.5-flash", 0, false, 100, 300));
        }

        public Task<AiDraftGenerationResult> RefineAsync(
            AiDraftRefinementRequest request,
            CancellationToken cancellationToken = default)
        {
            if (RefineOverride is not null)
            {
                return RefineOverride(request);
            }

            var refined = request.CurrentDraft with
            {
                Metadata = request.CurrentDraft.Metadata with { Name = "Refined Delhi to Manali" }
            };
            return Task.FromResult(new AiDraftGenerationResult(refined, "Gemini", "gemini-2.5-flash", 0, false, 120, 320));
        }

        public Task<AiPlanDiscussionResult> DiscussAsync(
            AiPlanDiscussionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (DiscussOverride is not null)
            {
                return DiscussOverride(request);
            }

            return Task.FromResult(new AiPlanDiscussionResult(
                Reply: "2 days gives ~560 km round trip, totally feasible with an early 6 AM departure.",
                SuggestedAction: "Extend to 3 days if you also want to visit Ajmer.",
                SuggestedActionKind: request.CurrentDraft is null ? "Prompt" : "Refine",
                ProviderName: "Gemini",
                ModelName: "gemini-3.6-flash",
                RetryCount: 0,
                InputTokens: 80,
                OutputTokens: 95));
        }
    }

    private sealed class FakePlaceResolutionService : IPlaceResolutionService
    {
        public Task<PlaceResolutionOutcome> ResolvePlaceAsync(
            string searchQuery,
            string? approximateLocation,
            CancellationToken cancellationToken = default)
        {
            if (searchQuery.Contains("India Gate", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new PlaceResolutionOutcome(
                    PlaceResolutionStatus.Resolved,
                    new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Kartavya Path, New Delhi, India", 28.6129, 77.2295),
                    [],
                    null));
            }

            if (searchQuery.Contains("Manali", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new PlaceResolutionOutcome(
                    PlaceResolutionStatus.Resolved,
                    new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Manali, Himachal Pradesh, India", 32.2432, 77.1892),
                    [],
                    null));
            }

            return Task.FromResult(new PlaceResolutionOutcome(PlaceResolutionStatus.Unresolved, null, [], "Unresolved"));
        }

        public Task<VerifiedPlaceResult?> VerifyPlaceByIdAsync(
            string placeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<VerifiedPlaceResult?>(placeId switch
            {
                "ChIJ_Delhi" => new VerifiedPlaceResult("ChIJ_Delhi", "India Gate", "Kartavya Path, New Delhi, India", 28.6129, 77.2295),
                "ChIJ_Manali" => new VerifiedPlaceResult("ChIJ_Manali", "Manali", "Manali, Himachal Pradesh, India", 32.2432, 77.1892),
                _ => null
            });
        }
    }

    private sealed class FakeRouteDistanceService : IRouteDistanceService
    {
        public Task<RouteDistanceResult> ComputeDrivingDistanceKmAsync(
            IReadOnlyList<VerifiedWaypoint> orderedWaypoints,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new RouteDistanceResult(true, 540.0m, null));
        }
    }

    private HttpClient CreateConfiguredClient(
        FakeDraftGenerator? generator = null,
        Action<RateLimitingSettings>? configureRateLimits = null)
    {
        var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IExpeditionDraftGenerator>();
                services.RemoveAll<IExpeditionPlanAdvisor>();
                services.RemoveAll<IPlaceResolutionService>();
                services.RemoveAll<IRouteDistanceService>();

                var fakeGenerator = generator ?? new FakeDraftGenerator();
                services.AddSingleton<IExpeditionDraftGenerator>(fakeGenerator);
                services.AddSingleton<IExpeditionPlanAdvisor>(fakeGenerator);
                services.AddSingleton<IPlaceResolutionService>(new FakePlaceResolutionService());
                services.AddSingleton<IRouteDistanceService>(new FakeRouteDistanceService());

                if (configureRateLimits is not null)
                {
                    services.Configure(configureRateLimits);
                }
            });
        });

        return customFactory.CreateClient();
    }

    private static async Task RegisterAndAuthenticateAsync(HttpClient client)
    {
        var email = $"copilot_{Guid.NewGuid():N}@example.com";
        const string password = "SecurePassword123!";

        var registerRes = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password));
        registerRes.EnsureSuccessStatusCode();

        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        loginRes.EnsureSuccessStatusCode();

        var login = await loginRes.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
    }

    [Fact]
    public async Task CopilotEndpoints_WithoutAuth_Return401Unauthorized()
    {
        var client = CreateConfiguredClient();

        var statusRes = await client.GetAsync("/api/copilot/status");
        var genRes = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest("5-day ride to Ladakh"));
        var approveRes = await client.PostAsJsonAsync("/api/copilot/drafts/approve", new { });

        Assert.Equal(HttpStatusCode.Unauthorized, statusRes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, genRes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, approveRes.StatusCode);
    }

    [Fact]
    public async Task CopilotStatus_WhenUnconfigured_ReturnsEnabledFalse_AndStartupSucceeds()
    {
        var client = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(client);

        var statusRes = await client.GetAsync("/api/copilot/status");
        statusRes.EnsureSuccessStatusCode();

        var body = await statusRes.Content.ReadFromJsonAsync<CopilotStatusResponse>();
        Assert.NotNull(body);
        Assert.False(body!.Enabled);
    }

    [Fact]
    public async Task Generate_DoesNotCreateTrip_UntilExplicitIdempotentApprove()
    {
        var client = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(client);

        // 1. Generate draft
        var genRes = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest(
            "Plan a 3 day motorcycle ride from Delhi to Manali",
            VehicleMileageKmPerLitre: 30m,
            FuelPricePerLitre: 100m));

        Assert.Equal(HttpStatusCode.OK, genRes.StatusCode);
        var draft = await genRes.Content.ReadFromJsonAsync<ExpeditionDraftDto>(ApiJsonOptions);
        Assert.NotNull(draft);
        Assert.Equal(1, draft!.Revision);
        Assert.Equal(1800.00m, draft.FuelContext.EstimatedFuelCost);

        // Verify zero persisted trips before approval.
        var tripsBefore = await client.GetFromJsonAsync<List<TripResponse>>("/api/trips", ApiJsonOptions);
        Assert.NotNull(tripsBefore);
        Assert.Empty(tripsBefore!);

        // 2. Refine draft
        var refineRes = await client.PostAsJsonAsync("/api/copilot/drafts/refine", new RefineExpeditionDraftRequest(
            draft,
            "Update title to Refined Delhi to Manali"), ApiJsonOptions);

        Assert.Equal(HttpStatusCode.OK, refineRes.StatusCode);
        var refined = await refineRes.Content.ReadFromJsonAsync<ExpeditionDraftDto>(ApiJsonOptions);
        Assert.NotNull(refined);
        Assert.Equal(2, refined!.Revision);
        Assert.Equal("Refined Delhi to Manali", refined.Metadata.Name);

        // Still zero persisted trips before approval.
        var tripsBeforeApprove = await client.GetFromJsonAsync<List<TripResponse>>("/api/trips", ApiJsonOptions);
        Assert.Empty(tripsBeforeApprove!);

        // 3. Explicit approval + sequential & concurrent idempotency
        var approvalRequestId = Guid.NewGuid();
        var approvePayload = new ApproveExpeditionDraftRequest(approvalRequestId, refined);

        var approveTasks = await Task.WhenAll(
            client.PostAsJsonAsync("/api/copilot/drafts/approve", approvePayload, ApiJsonOptions),
            client.PostAsJsonAsync("/api/copilot/drafts/approve", approvePayload, ApiJsonOptions));

        Assert.All(approveTasks, res =>
            Assert.True(res.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, $"Unexpected status: {res.StatusCode}"));

        var trip1 = await approveTasks[0].Content.ReadFromJsonAsync<TripResponse>(ApiJsonOptions);
        var trip2 = await approveTasks[1].Content.ReadFromJsonAsync<TripResponse>(ApiJsonOptions);
        Assert.NotNull(trip1);
        Assert.NotNull(trip2);
        Assert.Equal(trip1!.Id, trip2!.Id);

        var tripsAfter = await client.GetFromJsonAsync<List<TripResponse>>("/api/trips", ApiJsonOptions);
        Assert.Single(tripsAfter!);
    }

    [Fact]
    public async Task Approve_WithForgedPlaceId_Returns422AndPersistsZeroTrips_WhileManualCreateStillWorks()
    {
        var client = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(client);

        var genRes = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest(
            "Plan a 3 day motorcycle ride from Delhi to Manali"));
        var draft = await genRes.Content.ReadFromJsonAsync<ExpeditionDraftDto>(ApiJsonOptions);
        Assert.NotNull(draft);

        var forgedStops = draft!.Stops
            .Select((s, idx) => idx == 1
                ? s with { ResolvedPlace = s.ResolvedPlace! with { PlaceId = "FORGED_PLACE_ID" } }
                : s)
            .ToList();

        var tamperedDraft = draft with { Stops = forgedStops };
        var approveRes = await client.PostAsJsonAsync(
            "/api/copilot/drafts/approve",
            new ApproveExpeditionDraftRequest(Guid.NewGuid(), tamperedDraft),
            ApiJsonOptions);

        Assert.Equal((HttpStatusCode)422, approveRes.StatusCode);

        var tripsAfterFailure = await client.GetFromJsonAsync<List<TripResponse>>("/api/trips", ApiJsonOptions);
        Assert.Empty(tripsAfterFailure!);

        // Manual trip creation remains fully operational.
        var manualRes = await client.PostAsJsonAsync("/api/trips", new CreateTripRequest(
            "Manual Fallback Ride",
            "Created manually after copilot failure",
            new DateOnly(2026, 7, 1),
            new DateOnly(2026, 7, 5)));
        Assert.Equal(HttpStatusCode.Created, manualRes.StatusCode);
    }

    [Fact]
    public async Task Generate_ExceptionMappings_ReturnExpectedRfc7807Statuses()
    {
        var generator = new FakeDraftGenerator
        {
            GenerateOverride = _ => throw new CopilotUnavailableException("High demand 503")
        };
        var client = CreateConfiguredClient(generator);
        await RegisterAndAuthenticateAsync(client);

        var res503 = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest("Plan a 3 day ride to Ladakh"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, res503.StatusCode);
        var problem503 = await res503.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(503, problem503!.Status);

        generator.GenerateOverride = _ => throw new CopilotTimeoutException("Deadline exceeded");
        var res504 = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest("Plan a 3 day ride to Ladakh"));
        Assert.Equal(HttpStatusCode.GatewayTimeout, res504.StatusCode);

        generator.GenerateOverride = _ => throw new CopilotRateLimitException("Quota exceeded", retryAfterSeconds: 45);
        var res429 = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest("Plan a 3 day ride to Ladakh"));
        Assert.Equal(HttpStatusCode.TooManyRequests, res429.StatusCode);
        Assert.Equal("45", res429.Headers.GetValues("Retry-After").Single());

        generator.GenerateOverride = _ => throw new CopilotInvalidOutputException("Bad AI JSON");
        var res422 = await client.PostAsJsonAsync("/api/copilot/drafts/generate", new GenerateExpeditionDraftRequest("Plan a 3 day ride to Ladakh"));
        Assert.Equal((HttpStatusCode)422, res422.StatusCode);
    }

    [Fact]
    public async Task Generate_UserScopedRateLimiting_Returns429WhenLimitExceeded()
    {
        var client = CreateConfiguredClient(configureRateLimits: settings =>
        {
            settings.CopilotGenerate.PermitLimit = 2;
            settings.CopilotGenerate.WindowSeconds = 60;
        });
        await RegisterAndAuthenticateAsync(client);

        var req = new GenerateExpeditionDraftRequest("Plan a 3 day ride to Ladakh");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/copilot/drafts/generate", req)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/copilot/drafts/generate", req)).StatusCode);

        var blocked = await client.PostAsJsonAsync("/api/copilot/drafts/generate", req);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Discuss_Authenticated_ReturnsAdvisoryReplyWithoutPersistingTrips()
    {
        var client = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(client);

        var res = await client.PostAsJsonAsync(
            "/api/copilot/discuss",
            new DiscussExpeditionRequest(
                Message: "Are 2 days enough for Delhi to Jaipur?",
                History: [new CopilotChatTurnDto("user", "Riding a Triumph Scrambler 400X")],
                CurrentPrompt: "2 day Delhi to Jaipur ride"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var payload = await res.Content.ReadFromJsonAsync<DiscussExpeditionResponse>(ApiJsonOptions);
        Assert.NotNull(payload);
        Assert.Contains("560 km", payload!.Reply);
        Assert.Equal("Prompt", payload.SuggestedActionKind);

        var trips = await client.GetFromJsonAsync<List<TripResponse>>("/api/trips", ApiJsonOptions);
        Assert.Empty(trips!);
    }

    [Fact]
    public async Task Discuss_Unauthenticated_Returns401()
    {
        var client = CreateConfiguredClient();
        var res = await client.PostAsJsonAsync(
            "/api/copilot/discuss",
            new DiscussExpeditionRequest("Are 2 days enough for Delhi to Jaipur?"));

        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Discuss_WithOwnedAndUnownedTripId_EnforcesOwnership()
    {
        var ownerClient = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(ownerClient);

        var createdRes = await ownerClient.PostAsJsonAsync("/api/trips", new CreateTripRequest(
            "Saved Weekend Ride",
            "Testing trip-scoped discussion",
            new DateOnly(2026, 12, 26),
            new DateOnly(2026, 12, 27)));
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var createdTrip = await createdRes.Content.ReadFromJsonAsync<TripResponse>(ApiJsonOptions);

        var ownedDiscussRes = await ownerClient.PostAsJsonAsync(
            "/api/copilot/discuss",
            new DiscussExpeditionRequest(
                Message: "Is my pacing okay for this saved ride?",
                TripId: createdTrip!.Id));
        Assert.Equal(HttpStatusCode.OK, ownedDiscussRes.StatusCode);

        var otherClient = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(otherClient);
        var crossUserRes = await otherClient.PostAsJsonAsync(
            "/api/copilot/discuss",
            new DiscussExpeditionRequest(
                Message: "Can you read someone else's trip?",
                TripId: createdTrip.Id));
        Assert.Equal(HttpStatusCode.NotFound, crossUserRes.StatusCode);
    }

    [Fact]
    public async Task ApplyProposedEdits_EndToEnd_VerifiesPlacesEnforcesOwnershipAndUpdatesTrip()
    {
        var ownerClient = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(ownerClient);

        var createdRes = await ownerClient.PostAsJsonAsync("/api/trips", new CreateTripRequest(
            "Jaipur Weekend Ride",
            "Before chat edits",
            new DateOnly(2026, 12, 26),
            new DateOnly(2026, 12, 27)));
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var createdTrip = await createdRes.Content.ReadFromJsonAsync<TripResponse>(ApiJsonOptions);

        var applyRes = await ownerClient.PostAsJsonAsync(
            $"/api/copilot/trips/{createdTrip!.Id}/apply-edits",
            new ApplyProposedTripEditsRequest(new ProposedTripEditsDto(
                TripId: createdTrip.Id,
                Summary: "Extend ride and add Delhi stop + checklist",
                MetadataUpdate: new ProposedTripMetadataEditDto(UpdatedEndDate: new DateOnly(2026, 12, 28)),
                StopsToAdd:
                [
                    new DraftStopDto(
                        "add-1", 1, 1, "Delhi Start", "India Gate, New Delhi", "Delhi", TripStopCategory.Checkpoint,
                        new DateOnly(2026, 12, 26), new DateOnly(2026, 12, 26), "Meet point",
                        PlaceResolutionStatus.Resolved,
                        new VerifiedPlaceDto("ChIJ_Delhi", "Tampered Name", "Tampered Fake Street", 0.1, 0.1),
                        [])
                ],
                NonFuelEstimatesToAdd:
                [
                    new DraftBudgetEstimateDto(BudgetCategoryType.TollsAndPermits, "Expressway Tolls", 300m)
                ],
                ChecklistItemsToAdd:
                [
                    new ProposedChecklistItemDto("Riding Gear", "Reflective Vest", true)
                ])));

        Assert.Equal(HttpStatusCode.OK, applyRes.StatusCode);
        var applyBody = await applyRes.Content.ReadFromJsonAsync<ApplyProposedTripEditsResponse>(ApiJsonOptions);
        Assert.NotNull(applyBody);
        Assert.True(applyBody!.MetadataUpdated);
        Assert.Equal(1, applyBody.StopsAddedCount);
        Assert.Equal(1, applyBody.BudgetEstimatesAddedCount);
        Assert.Equal(1, applyBody.ChecklistItemsAddedCount);

        var updatedTrip = await ownerClient.GetFromJsonAsync<TripResponse>($"/api/trips/{createdTrip.Id}", ApiJsonOptions);
        Assert.Equal(new DateOnly(2026, 12, 28), updatedTrip!.EndDate);

        // Cross-user approval attempt returns 404
        var otherClient = CreateConfiguredClient();
        await RegisterAndAuthenticateAsync(otherClient);
        var crossUserApply = await otherClient.PostAsJsonAsync(
            $"/api/copilot/trips/{createdTrip.Id}/apply-edits",
            new ApplyProposedTripEditsRequest(new ProposedTripEditsDto(
                TripId: createdTrip.Id,
                Summary: "Unauthorized edit",
                ChecklistItemsToAdd: [new ProposedChecklistItemDto("Gear", "Item", false)])));
        Assert.Equal(HttpStatusCode.NotFound, crossUserApply.StatusCode);
    }
}
