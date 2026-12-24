using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Exceptions;
using RidePlanner.Domain.Enums;
using RidePlanner.Infrastructure.Copilot;

namespace RidePlanner.Api.IntegrationTests;

public class GeminiExpeditionDraftGeneratorTests
{
    private sealed class QueuedHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];

        public void EnqueueResponse(HttpStatusCode statusCode, string body, TimeSpan? retryAfter = null)
        {
            _responses.Enqueue((_, _) =>
            {
                var response = new HttpResponseMessage(statusCode)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };

                if (retryAfter.HasValue)
                {
                    response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter.Value);
                }

                return Task.FromResult(response);
            });
        }

        public void EnqueueHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _responses.Enqueue(handler);
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.Content is not null)
            {
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No queued HTTP response available for test.");
            }

            return await _responses.Dequeue()(request, cancellationToken);
        }
    }

    private static AiDraftGenerationRequest CreateSampleRequest() => new(
        Prompt: "Plan a 5-day motorcycle ride from Delhi to Ladakh via Manali under 25000 INR",
        PreferredStartDate: new DateOnly(2026, 6, 15),
        TargetBudget: 25000m,
        PreferredCurrencyCode: "INR",
        PreferredDistanceUnit: DistanceUnit.Kilometers,
        DefaultVehicleName: "Himalayan 450",
        DefaultFuelEfficiencyKmPerLitre: 30m);

    private static CopilotSettings CreateEnabledSettings() => new()
    {
        Enabled = true,
        Provider = "Gemini",
        Gemini = new GeminiSettings
        {
            ApiKey = "test-gemini-key",
            Model = "gemini-2.5-flash",
            FallbackModel = null,
            FallbackModels = [],
            BaseUrl = "https://generativelanguage.googleapis.com",
            InteractionsPath = "/v1beta/interactions",
            MaxOutputTokens = 4096,
            PerAttemptTimeoutSeconds = 10,
            TotalTimeoutSeconds = 30,
            RefineTotalTimeoutSeconds = 25,
            MaxRetries = 2,
            BaseRetryDelayMs = 100
        }
    };

    private static string ValidDraftJson() => """
        {
          "metadata": {
            "name": "Delhi to Ladakh Himalayan Run",
            "description": "5-day high-altitude motorcycle expedition via Manali.",
            "startDate": "2026-06-15",
            "endDate": "2026-06-19",
            "travelStyle": "AdventureMotorcycle"
          },
          "stops": [
            {
              "draftStopKey": "stop-1",
              "sequence": 1,
              "dayNumber": 1,
              "name": "New Delhi Start",
              "searchQuery": "India Gate, New Delhi, India",
              "approximateLocation": "New Delhi, India",
              "category": "Checkpoint",
              "arrivalDate": "2026-06-15",
              "departureDate": "2026-06-15",
              "notes": "Early morning departure."
            },
            {
              "draftStopKey": "stop-2",
              "sequence": 2,
              "dayNumber": 1,
              "name": "Manali Base",
              "searchQuery": "Manali, Himachal Pradesh, India",
              "approximateLocation": "Manali, HP, India",
              "category": "Hotel",
              "arrivalDate": "2026-06-15",
              "departureDate": "2026-06-16",
              "notes": "Overnight acclimatization."
            }
          ],
          "accommodations": [
            {
              "draftAccommodationKey": "stay-1",
              "linkedDraftStopKey": "stop-2",
              "name": "Manali Rider Homestay",
              "type": "Homestay",
              "checkInDate": "2026-06-15",
              "checkOutDate": "2026-06-16",
              "estimatedCost": 1800,
              "bookingNotes": "Covered bike parking."
            }
          ],
          "budgetAllocations": {
            "targetBudget": 25000,
            "nonFuelEstimates": [
              {
                "category": "Accommodation",
                "name": "Homestays",
                "estimatedAmount": 7200
              },
              {
                "category": "Food",
                "name": "Meals",
                "estimatedAmount": 4500
              }
            ]
          },
          "checklist": {
            "categories": [
              {
                "name": "Riding Gear",
                "items": [
                  { "title": "Thermal base layers", "isRequired": true }
                ]
              }
            ]
          }
        }
        """;

    private static string WrapInInteractionsStepsResponse(string textPayload, int inputTokens = 120, int outputTokens = 340) =>
        JsonSerializer.Serialize(new
        {
            id = "int_123",
            status = "completed",
            usage = new
            {
                total_input_tokens = inputTokens,
                total_output_tokens = outputTokens,
                total_tokens = inputTokens + outputTokens
            },
            steps = new[]
            {
                new
                {
                    type = "model_output",
                    content = new[]
                    {
                        new
                        {
                            type = "text",
                            text = textPayload
                        }
                    }
                }
            }
        });

    [Fact]
    public async Task GenerateAsync_WhenDisabledOrMissingApiKey_ThrowsCopilotUnavailable_WithoutHttpCall()
    {
        var handler = new QueuedHttpMessageHandler();
        var settings = Options.Create(new CopilotSettings { Enabled = false });
        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            settings,
            NullLogger<GeminiExpeditionDraftGenerator>.Instance);

        await Assert.ThrowsAsync<CopilotUnavailableException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GenerateAsync_ValidResponse_SendsInteractionsRequest_AndParsesDraftAndTokens()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 150, 420));

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var result = await generator.GenerateAsync(CreateSampleRequest());

        Assert.Single(handler.Requests);
        var sentRequest = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, sentRequest.Method);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", sentRequest.RequestUri?.ToString());
        Assert.Equal("test-gemini-key", sentRequest.Headers.GetValues("x-goog-api-key").Single());

        using var payloadDoc = JsonDocument.Parse(handler.RequestBodies[0]);
        var root = payloadDoc.RootElement;
        Assert.Equal("gemini-2.5-flash", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal("application/json", root.GetProperty("response_format").GetProperty("mime_type").GetString());

        // Verify schema excludes PlaceId/coordinates and Fuel category.
        var schemaText = root.GetProperty("response_format").GetProperty("schema").GetRawText();
        Assert.DoesNotContain("placeId", schemaText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("latitude", schemaText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"Fuel\"", root.GetProperty("response_format").GetProperty("schema")
            .GetProperty("properties").GetProperty("budgetAllocations")
            .GetProperty("properties").GetProperty("nonFuelEstimates").GetRawText());

        Assert.Equal("Delhi to Ladakh Himalayan Run", result.Draft.Metadata.Name);
        Assert.Equal(2, result.Draft.Stops.Count);
        Assert.Equal("Gemini", result.ProviderName);
        Assert.Equal(0, result.RetryCount);
        Assert.False(result.SchemaCorrectionAttempted);
        Assert.Equal(150, result.InputTokens);
        Assert.Equal(420, result.OutputTokens);
    }

    [Fact]
    public async Task GenerateAsync_RecoversFromTransient503HighDemandBurst_WithinRetryBudget()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"error":{"code":503,"message":"High demand"}}""");
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"error":{"code":503,"message":"High demand"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson()));

        var recordedDelays = new List<TimeSpan>();
        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (delay, _) =>
            {
                recordedDelays.Add(delay);
                return Task.CompletedTask;
            },
            () => 0.5);

        var result = await generator.GenerateAsync(CreateSampleRequest());

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, recordedDelays.Count);
        Assert.Equal(2, result.RetryCount);
        Assert.Equal("Delhi to Ladakh Himalayan Run", result.Draft.Metadata.Name);
    }

    [Fact]
    public async Task GenerateAsync_When503ExhaustsRetries_ThrowsCopilotUnavailableException()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, "{}");
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, "{}");
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, "{}");

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        await Assert.ThrowsAsync<CopilotUnavailableException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task GenerateAsync_When429RetryAfterExceedsDeadline_FailsFastWithCopilotRateLimitException()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, "{}", retryAfter: TimeSpan.FromSeconds(120));

        var delayCalled = false;
        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) =>
            {
                delayCalled = true;
                return Task.CompletedTask;
            },
            () => 0.5);

        var ex = await Assert.ThrowsAsync<CopilotRateLimitException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Single(handler.Requests);
        Assert.False(delayCalled);
        Assert.Equal(120, ex.RetryAfterSeconds);
    }

    [Fact]
    public async Task GenerateAsync_NonRetryable401_FailsImmediatelyWithZeroRetries()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.Unauthorized, """{"error":"invalid api key"}""");

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        await Assert.ThrowsAsync<CopilotUnavailableException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GenerateAsync_MalformedJson_PerformsSingleSchemaCorrectionRetry_AndSucceeds()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse("{ invalid json", 50, 20));
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 180, 400));

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var result = await generator.GenerateAsync(CreateSampleRequest());

        Assert.Equal(2, handler.Requests.Count);
        Assert.True(result.SchemaCorrectionAttempted);
        Assert.Equal(230, result.InputTokens);
        Assert.Equal(420, result.OutputTokens);
    }

    [Fact]
    public async Task GenerateAsync_WhenFuelCategoryInjectedAfterCorrection_ThrowsCopilotInvalidOutputException()
    {
        var rogueJson = ValidDraftJson().Replace("\"Food\"", "\"Fuel\"");
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(rogueJson));
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(rogueJson));

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        await Assert.ThrowsAsync<CopilotInvalidOutputException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GenerateAsync_WhenTotalDeadlineExceeded_ThrowsCopilotTimeoutException()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var settings = CreateEnabledSettings();
        settings.Gemini.PerAttemptTimeoutSeconds = 1;
        settings.Gemini.TotalTimeoutSeconds = 1;
        settings.Gemini.MaxRetries = 0;

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance);

        await Assert.ThrowsAsync<CopilotTimeoutException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));
    }

    [Fact]
    public async Task RefineAsync_SendsDraftAndInstruction_AndParsesOutputsEnvelope()
    {
        var handler = new QueuedHttpMessageHandler();
        var outputsResponse = JsonSerializer.Serialize(new
        {
            id = "int_456",
            usage = new { total_input_tokens = 200, total_output_tokens = 350 },
            outputs = new[] { new { type = "text", text = ValidDraftJson() } }
        });
        handler.EnqueueResponse(HttpStatusCode.OK, outputsResponse);

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var initial = new AiRawExpeditionDraft(
            new AiRawMetadata("Initial Ride", "Desc", new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 19), "Tour"),
            [
                new AiRawStop("stop-1", 1, 1, "Delhi", "New Delhi", "Delhi", TripStopCategory.Checkpoint, new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 15), null)
            ],
            [],
            new AiRawBudgetAllocations(25000m, []),
            new AiRawChecklist([]));

        var result = await generator.RefineAsync(new AiDraftRefinementRequest(
            initial,
            "Add Manali overnight stop",
            "INR",
            DistanceUnit.Kilometers,
            "Himalayan 450",
            30m));

        Assert.Single(handler.Requests);
        Assert.Contains("Add Manali overnight stop", handler.RequestBodies[0]);
        Assert.Equal("Delhi to Ladakh Himalayan Run", result.Draft.Metadata.Name);
        Assert.Equal(200, result.InputTokens);
        Assert.Equal(350, result.OutputTokens);
    }

    [Fact]
    public async Task GenerateAsync_When503RetryAfterLeavesInsufficientAttemptHeadroom_FailsFastWith503Unavailable()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.6-flash is currently experiencing high demand."}}""",
            retryAfter: TimeSpan.FromSeconds(25));

        var settings = CreateEnabledSettings();
        settings.Gemini.TotalTimeoutSeconds = 30;
        settings.Gemini.PerAttemptTimeoutSeconds = 20;

        var delayCalled = false;
        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) =>
            {
                delayCalled = true;
                return Task.CompletedTask;
            },
            () => 0.5);

        var ex = await Assert.ThrowsAsync<CopilotUnavailableException>(() =>
            generator.GenerateAsync(CreateSampleRequest()));

        Assert.Single(handler.Requests);
        Assert.False(delayCalled);
        Assert.Contains("high demand", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DiscussAsync_SendsAdvisorySchema_AndParsesReplyAndSuggestedAction()
    {
        var handler = new QueuedHttpMessageHandler();
        var advisoryPayload = JsonSerializer.Serialize(new
        {
            reply = "Delhi to Jaipur is ~280 km each way, so 2 days works well if you start around 6 AM.",
            suggestedAction = "Include a breakfast stop at Behror and a buffer afternoon at Nahargarh Fort.",
            suggestedActionKind = "Prompt"
        });
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(advisoryPayload, 85, 130));

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(CreateEnabledSettings()),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var result = await generator.DiscussAsync(new AiPlanDiscussionRequest(
            Message: "Are 2 days enough for Delhi to Jaipur?",
            History: [new AiChatTurn("user", "Thinking about riding on my Scrambler 400X.")],
            CurrentDraft: null,
            CurrentPrompt: "Create a 2 day Delhi to Jaipur ride",
            PreferredCurrencyCode: "INR",
            PreferredDistanceUnit: DistanceUnit.Kilometers,
            DefaultVehicleName: "Scrambler 400X",
            DefaultFuelEfficiencyKmPerLitre: 28m));

        Assert.Single(handler.Requests);
        Assert.Contains("Are 2 days enough for Delhi to Jaipur?", handler.RequestBodies[0]);
        Assert.Contains("Scrambler 400X", handler.RequestBodies[0]);
        Assert.Contains("280 km", result.Reply);
        Assert.Equal("Prompt", result.SuggestedActionKind);
        Assert.Contains("Nahargarh", result.SuggestedAction);
    }

    [Fact]
    public async Task GenerateAsync_WhenPrimaryReturns503WithLongRetryAfter_FailsOverToFallbackModel()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.6-flash is currently experiencing high demand."}}""",
            retryAfter: TimeSpan.FromSeconds(30));
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            WrapInInteractionsStepsResponse(ValidDraftJson(), 120, 350));

        var settings = CreateEnabledSettings();
        settings.Gemini.Model = "gemini-3.6-flash";
        settings.Gemini.FallbackModel = "gemini-3.5-flash-lite";
        settings.Gemini.TotalTimeoutSeconds = 35;

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var result = await generator.GenerateAsync(CreateSampleRequest());

        Assert.Equal(2, handler.Requests.Count);
        using var firstDoc = JsonDocument.Parse(handler.RequestBodies[0]);
        using var secondDoc = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal("gemini-3.6-flash", firstDoc.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.5-flash-lite", secondDoc.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.5-flash-lite", result.ModelName);
        Assert.Equal("Delhi to Ladakh Himalayan Run", result.Draft.Metadata.Name);
    }

    [Fact]
    public async Task GenerateAsync_WhenFallbackAlsoReturns503_RotatesBackToPrimaryInsteadOfRetryingSameOverloadedModel()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.5-flash-lite temporarily busy."}}""");
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.6-flash is currently experiencing high demand."}}""");
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            WrapInInteractionsStepsResponse(ValidDraftJson(), 110, 320));

        var settings = CreateEnabledSettings();
        settings.Gemini.Model = "gemini-3.5-flash-lite";
        settings.Gemini.FallbackModel = "gemini-3.6-flash";
        settings.Gemini.MaxRetries = 2;
        settings.Gemini.TotalTimeoutSeconds = 35;

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var result = await generator.GenerateAsync(CreateSampleRequest());

        Assert.Equal(3, handler.Requests.Count);
        using var doc0 = JsonDocument.Parse(handler.RequestBodies[0]);
        using var doc1 = JsonDocument.Parse(handler.RequestBodies[1]);
        using var doc2 = JsonDocument.Parse(handler.RequestBodies[2]);
        Assert.Equal("gemini-3.5-flash-lite", doc0.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.6-flash", doc1.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.5-flash-lite", doc2.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.5-flash-lite", result.ModelName);
    }

    [Fact]
    public async Task DiscussAsync_SupportsMultipleConfiguredFallbackModelsAndReportsTriedModelsOnExhaustion()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.5-flash-lite busy."}}""");
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-3.6-flash is currently experiencing high demand."}}""");
        handler.EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":{"code":503,"message":"gemini-2.5-flash busy."}}""");

        var settings = CreateEnabledSettings();
        settings.Gemini.Model = "gemini-3.5-flash-lite";
        settings.Gemini.FallbackModel = "gemini-3.6-flash";
        settings.Gemini.FallbackModels = ["gemini-2.5-flash"];
        settings.Gemini.MaxRetries = 2;
        settings.Gemini.DiscussTotalTimeoutSeconds = 35;

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5);

        var ex = await Assert.ThrowsAsync<CopilotUnavailableException>(() =>
            generator.DiscussAsync(new AiPlanDiscussionRequest(
                Message: "Are 2 days enough?",
                History: [],
                CurrentDraft: null,
                CurrentPrompt: "Delhi to Jaipur",
                PreferredCurrencyCode: "INR",
                PreferredDistanceUnit: DistanceUnit.Kilometers,
                DefaultVehicleName: null,
                DefaultFuelEfficiencyKmPerLitre: null)));

        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("gemini-3.5-flash-lite", ex.Message);
        Assert.Contains("gemini-3.6-flash", ex.Message);
        Assert.Contains("gemini-2.5-flash", ex.Message);
    }

    [Fact]
    public async Task CooldownTracker_StartsNextRequestOnHealthyFallbackAfterRepeated503_AndRecoversAfterExpiry()
    {
        var now = DateTimeOffset.UtcNow;
        var tracker = new GeminiModelCooldownTracker(() => now);

        var handler = new QueuedHttpMessageHandler();
        // Request 1: primary 503 -> fallback OK (failure #1)
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"error":{"code":503,"message":"busy"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 100, 200));
        // Request 2: primary 503 -> fallback OK (failure #2 => triggers 60s cooldown!)
        handler.EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"error":{"code":503,"message":"busy"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 100, 200));
        // Request 3 (during cooldown): goes straight to fallback! (only 1 HTTP request)
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 100, 200));
        // Request 4 (after cooldown expires): probes primary again!
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 100, 200));

        var settings = CreateEnabledSettings();
        settings.Gemini.Model = "gemini-3.6-flash";
        settings.Gemini.FallbackModel = "gemini-3.5-flash-lite";
        settings.Gemini.ModelCooldownFailureThreshold = 2;
        settings.Gemini.ModelCooldownSeconds = 60;

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5,
            tracker);

        await generator.GenerateAsync(CreateSampleRequest());
        Assert.False(tracker.IsInCooldown("gemini-3.6-flash"));

        await generator.GenerateAsync(CreateSampleRequest());
        Assert.True(tracker.IsInCooldown("gemini-3.6-flash"));

        // Request 3: skips cooling-down 3.6-flash and starts directly on 3.5-flash-lite
        var req3Result = await generator.GenerateAsync(CreateSampleRequest());
        Assert.Equal("gemini-3.5-flash-lite", req3Result.ModelName);
        using var req3Doc = JsonDocument.Parse(handler.RequestBodies[4]);
        Assert.Equal("gemini-3.5-flash-lite", req3Doc.RootElement.GetProperty("model").GetString());

        // Advance past cooldown -> probes 3.6-flash again and clears state on success
        now = now.AddSeconds(61);
        var req4Result = await generator.GenerateAsync(CreateSampleRequest());
        Assert.Equal("gemini-3.6-flash", req4Result.ModelName);
        Assert.False(tracker.IsInCooldown("gemini-3.6-flash"));
    }

    [Fact]
    public async Task TaskBasedRouting_UsesGenerateModelForDraftGeneration_AndPrimaryModelForDiscuss()
    {
        var handler = new QueuedHttpMessageHandler();
        handler.EnqueueResponse(HttpStatusCode.OK, WrapInInteractionsStepsResponse(ValidDraftJson(), 120, 300));
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            WrapInInteractionsStepsResponse(
                """{"reply":"2 days works nicely for Delhi to Agra.","suggestedAction":"","suggestedActionKind":"None"}""",
                80,
                60));

        var settings = CreateEnabledSettings();
        settings.Gemini.Model = "gemini-3.5-flash-lite";
        settings.Gemini.GenerateModel = "gemini-3.6-flash";
        settings.Gemini.FallbackModel = "gemini-3.6-flash";
        settings.Gemini.FallbackModels = ["gemini-3.8-flash"];

        var generator = new GeminiExpeditionDraftGenerator(
            new HttpClient(handler),
            Options.Create(settings),
            NullLogger<GeminiExpeditionDraftGenerator>.Instance,
            (_, _) => Task.CompletedTask,
            () => 0.5,
            new GeminiModelCooldownTracker());

        var genResult = await generator.GenerateAsync(CreateSampleRequest());
        var discussResult = await generator.DiscussAsync(new AiPlanDiscussionRequest(
            Message: "Are 2 days enough?",
            History: [],
            CurrentDraft: null,
            CurrentPrompt: null,
            PreferredCurrencyCode: "INR",
            PreferredDistanceUnit: DistanceUnit.Kilometers,
            DefaultVehicleName: null,
            DefaultFuelEfficiencyKmPerLitre: null));

        using var genDoc = JsonDocument.Parse(handler.RequestBodies[0]);
        using var discussDoc = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal("gemini-3.6-flash", genDoc.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.6-flash", genResult.ModelName);
        Assert.Equal("gemini-3.5-flash-lite", discussDoc.RootElement.GetProperty("model").GetString());
        Assert.Equal("gemini-3.5-flash-lite", discussResult.ModelName);
    }
}
