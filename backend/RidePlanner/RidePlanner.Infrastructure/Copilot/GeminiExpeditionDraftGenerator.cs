using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Infrastructure.Copilot;

public sealed class GeminiExpeditionDraftGenerator : IExpeditionDraftGenerator, IExpeditionPlanAdvisor
{
    private const string ProviderName = "Gemini";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private readonly HttpClient _httpClient;
    private readonly CopilotSettings _settings;
    private readonly ILogger<GeminiExpeditionDraftGenerator> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly Func<double> _randomNextDouble;

    public GeminiExpeditionDraftGenerator(
        HttpClient httpClient,
        IOptions<CopilotSettings> settings,
        ILogger<GeminiExpeditionDraftGenerator> logger)
        : this(httpClient, settings, logger, Task.Delay, Random.Shared.NextDouble)
    {
    }

    internal GeminiExpeditionDraftGenerator(
        HttpClient httpClient,
        IOptions<CopilotSettings> settings,
        ILogger<GeminiExpeditionDraftGenerator> logger,
        Func<TimeSpan, CancellationToken, Task> delayAsync,
        Func<double> randomNextDouble)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
        _delayAsync = delayAsync;
        _randomNextDouble = randomNextDouble;
    }

    public Task<AiDraftGenerationResult> GenerateAsync(
        AiDraftGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        var inputText = BuildGenerationPrompt(request);
        return ExecuteWithSchemaCorrectionAsync(
            operation: "Generate",
            inputText: inputText,
            totalTimeoutSeconds: _settings.Gemini.TotalTimeoutSeconds,
            cancellationToken: cancellationToken);
    }

    public Task<AiDraftGenerationResult> RefineAsync(
        AiDraftRefinementRequest request,
        CancellationToken cancellationToken = default)
    {
        var inputText = BuildRefinementPrompt(request);
        return ExecuteWithSchemaCorrectionAsync(
            operation: "Refine",
            inputText: inputText,
            totalTimeoutSeconds: _settings.Gemini.RefineTotalTimeoutSeconds,
            cancellationToken: cancellationToken);
    }

    public async Task<AiPlanDiscussionResult> DiscussAsync(
        AiPlanDiscussionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.IsGeminiConfiguredAndEnabled)
        {
            throw new CopilotUnavailableException("AI Expedition Copilot is disabled or not configured.");
        }

        var stopwatch = Stopwatch.StartNew();
        var totalTimeoutSeconds = Math.Max(1, _settings.Gemini.DiscussTotalTimeoutSeconds);
        var deadlineUtc = DateTimeOffset.UtcNow.AddSeconds(totalTimeoutSeconds);
        using var totalCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        totalCts.CancelAfter(TimeSpan.FromSeconds(totalTimeoutSeconds));

        var totalRetries = 0;
        var inputText = BuildDiscussionPrompt(request);

        try
        {
            var attempt = await SendWithRetriesAsync(
                inputText,
                deadlineUtc,
                totalCts.Token,
                cancellationToken,
                systemInstructionOverride: BuildAdvisorySystemInstruction(),
                responseSchemaOverride: GeminiInteractionsSchemaBuilder.GetAdvisoryChatSchema());

            totalRetries = attempt.RetryCount;
            var (reply, suggestedAction, suggestedKind) = ParseAdvisoryReply(
                attempt.RawText,
                request.CurrentDraft is not null,
                request.PersistedTrip is not null);

            LogTelemetry(
                operation: "Discuss",
                latencyMs: stopwatch.ElapsedMilliseconds,
                retryCount: totalRetries,
                schemaCorrectionAttempted: false,
                inputTokens: attempt.InputTokens,
                outputTokens: attempt.OutputTokens,
                outcome: "Success");

            return new AiPlanDiscussionResult(
                reply,
                suggestedAction,
                suggestedKind,
                ProviderName,
                _settings.Gemini.Model,
                totalRetries,
                attempt.InputTokens,
                attempt.OutputTokens);
        }
        catch (CopilotRateLimitException)
        {
            LogTelemetry("Discuss", stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "429");
            throw;
        }
        catch (CopilotUnavailableException)
        {
            LogTelemetry("Discuss", stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "503");
            throw;
        }
        catch (CopilotTimeoutException)
        {
            LogTelemetry("Discuss", stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "504");
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTelemetry("Discuss", stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "504");
            throw new CopilotTimeoutException("AI plan discussion exceeded the configured time budget.");
        }
    }

    private async Task<AiDraftGenerationResult> ExecuteWithSchemaCorrectionAsync(
        string operation,
        string inputText,
        int totalTimeoutSeconds,
        CancellationToken cancellationToken)
    {
        if (!_settings.IsGeminiConfiguredAndEnabled)
        {
            throw new CopilotUnavailableException("AI Expedition Copilot is disabled or not configured.");
        }

        var stopwatch = Stopwatch.StartNew();
        var deadlineUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, totalTimeoutSeconds));
        using var totalCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        totalCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, totalTimeoutSeconds)));

        var totalRetries = 0;
        var totalInputTokens = 0;
        var totalOutputTokens = 0;
        var hasUsage = false;
        var schemaCorrectionAttempted = false;

        try
        {
            var firstAttempt = await SendWithRetriesAsync(
                inputText,
                deadlineUtc,
                totalCts.Token,
                cancellationToken);

            totalRetries += firstAttempt.RetryCount;
            AccumulateTokens(firstAttempt, ref totalInputTokens, ref totalOutputTokens, ref hasUsage);

            if (TryParseAndValidateRawDraft(firstAttempt.RawText, out var draft, out var parseErrors))
            {
                LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                    hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "Success");

                return new AiDraftGenerationResult(
                    draft!,
                    ProviderName,
                    _settings.Gemini.Model,
                    totalRetries,
                    SchemaCorrectionAttempted: false,
                    hasUsage ? totalInputTokens : null,
                    hasUsage ? totalOutputTokens : null);
            }

            // At most one schema-correction attempt if model output failed structural validation.
            schemaCorrectionAttempted = true;
            var correctionPrompt = BuildSchemaCorrectionPrompt(inputText, firstAttempt.RawText, parseErrors);
            var correctionAttempt = await SendWithRetriesAsync(
                correctionPrompt,
                deadlineUtc,
                totalCts.Token,
                cancellationToken);

            totalRetries += correctionAttempt.RetryCount;
            AccumulateTokens(correctionAttempt, ref totalInputTokens, ref totalOutputTokens, ref hasUsage);

            if (TryParseAndValidateRawDraft(correctionAttempt.RawText, out var correctedDraft, out var correctedErrors))
            {
                LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                    hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "SuccessAfterSchemaCorrection");

                return new AiDraftGenerationResult(
                    correctedDraft!,
                    ProviderName,
                    _settings.Gemini.Model,
                    totalRetries,
                    SchemaCorrectionAttempted: true,
                    hasUsage ? totalInputTokens : null,
                    hasUsage ? totalOutputTokens : null);
            }

            LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "422");

            throw new CopilotInvalidOutputException(
                "AI returned an expedition structure that failed validation after schema correction.",
                new Dictionary<string, string[]> { ["aiOutput"] = correctedErrors.ToArray() });
        }
        catch (CopilotRateLimitException)
        {
            LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "429");
            throw;
        }
        catch (CopilotUnavailableException)
        {
            LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "503");
            throw;
        }
        catch (CopilotTimeoutException)
        {
            LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "504");
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTelemetry(operation, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "504");
            throw new CopilotTimeoutException("AI expedition generation exceeded the configured time budget.");
        }
    }

    private async Task<GeminiHttpAttemptResult> SendWithRetriesAsync(
        string inputText,
        DateTimeOffset deadlineUtc,
        CancellationToken totalToken,
        CancellationToken callerToken,
        string? systemInstructionOverride = null,
        JsonElement? responseSchemaOverride = null)
    {
        var maxRetries = Math.Max(0, _settings.Gemini.MaxRetries);
        var endpointUri = BuildEndpointUri();

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            if (totalToken.IsCancellationRequested)
            {
                if (callerToken.IsCancellationRequested)
                {
                    callerToken.ThrowIfCancellationRequested();
                }

                throw new CopilotTimeoutException("AI expedition generation exceeded the total request deadline.");
            }

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(totalToken);
            attemptCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.Gemini.PerAttemptTimeoutSeconds)));

            HttpResponseMessage? response = null;
            try
            {
                using var httpRequest = BuildHttpRequest(
                    endpointUri,
                    inputText,
                    systemInstructionOverride,
                    responseSchemaOverride);
                response = await _httpClient.SendAsync(httpRequest, attemptCts.Token);

                if (response.IsSuccessStatusCode)
                {
                    var responseJson = await response.Content.ReadAsStringAsync(attemptCts.Token);
                    var parsed = ParseInteractionsEnvelope(responseJson);
                    return new GeminiHttpAttemptResult(
                        parsed.Text,
                        attempt,
                        parsed.InputTokens,
                        parsed.OutputTokens);
                }

                var statusCode = response.StatusCode;
                var providerMessage = await ReadSafeProviderErrorMessageAsync(response, attemptCts.Token);
                _logger.LogWarning(
                    "Gemini request failed with HTTP {StatusCode} on model {Model}. ProviderError={ProviderError}",
                    (int)statusCode,
                    _settings.Gemini.Model,
                    providerMessage ?? "none");

                if (!IsRetryableStatusCode(statusCode))
                {
                    if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        throw new CopilotUnavailableException("AI provider rejected the configured credentials.");
                    }

                    var suffix = string.IsNullOrWhiteSpace(providerMessage) ? string.Empty : $" ({providerMessage})";
                    throw new CopilotInvalidOutputException(
                        $"AI provider rejected the request with status {(int)statusCode}.{suffix}");
                }

                if (attempt == maxRetries)
                {
                    ThrowExhaustedException(statusCode, ExtractRetryAfterSeconds(response), providerMessage);
                }

                var delay = ComputeRetryDelay(response, attempt, deadlineUtc, statusCode, providerMessage);
                await _delayAsync(delay, totalToken);
            }
            catch (HttpRequestException) when (attempt < maxRetries)
            {
                var delay = ComputeBackoffDelay(attempt, deadlineUtc, HttpStatusCode.ServiceUnavailable);
                await _delayAsync(delay, totalToken);
            }
            catch (HttpRequestException)
            {
                throw new CopilotUnavailableException("Unable to reach the AI provider after bounded retries.");
            }
            catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && !totalToken.IsCancellationRequested && attempt < maxRetries)
            {
                // Per-attempt timeout only; total deadline still has budget.
                var delay = ComputeBackoffDelay(attempt, deadlineUtc, HttpStatusCode.GatewayTimeout);
                await _delayAsync(delay, totalToken);
            }
            catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
            {
                throw new CopilotTimeoutException("AI expedition generation timed out.");
            }
            finally
            {
                response?.Dispose();
            }
        }

        throw new CopilotUnavailableException("AI provider is temporarily unavailable.");
    }

    private HttpRequestMessage BuildHttpRequest(
        Uri endpointUri,
        string inputText,
        string? systemInstructionOverride = null,
        JsonElement? responseSchemaOverride = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpointUri);
        request.Headers.Add("x-goog-api-key", _settings.Gemini.ApiKey.Trim());

        var generationConfig = new Dictionary<string, object>
        {
            ["max_output_tokens"] = _settings.Gemini.MaxOutputTokens
        };

        if (_settings.Gemini.Temperature.HasValue)
        {
            generationConfig["temperature"] = _settings.Gemini.Temperature.Value;
        }

        if (!string.IsNullOrWhiteSpace(_settings.Gemini.ThinkingLevel))
        {
            generationConfig["thinking_level"] = _settings.Gemini.ThinkingLevel.Trim();
        }

        var payload = new
        {
            model = _settings.Gemini.Model,
            input = inputText,
            system_instruction = systemInstructionOverride ?? BuildSystemInstruction(),
            response_format = new
            {
                type = "text",
                mime_type = "application/json",
                schema = responseSchemaOverride ?? GeminiInteractionsSchemaBuilder.GetDraftSchema()
            },
            generation_config = generationConfig,
            store = false
        };

        request.Content = JsonContent.Create(payload);
        return request;
    }

    private static async Task<string?> ReadSafeProviderErrorMessageAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("error", out var errorObj) &&
                errorObj.ValueKind == JsonValueKind.Object &&
                errorObj.TryGetProperty("message", out var msgElem) &&
                msgElem.ValueKind == JsonValueKind.String)
            {
                var msg = msgElem.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(msg))
                {
                    return msg.Length <= 220 ? msg : msg[..220] + "...";
                }
            }
        }
        catch
        {
            // Ignore malformed or unreadable error body; status code alone still drives error mapping.
        }

        return null;
    }

    private Uri BuildEndpointUri()
    {
        var baseUrl = _settings.Gemini.BaseUrl.TrimEnd('/');
        var path = _settings.Gemini.InteractionsPath.StartsWith('/')
            ? _settings.Gemini.InteractionsPath
            : "/" + _settings.Gemini.InteractionsPath;

        return new Uri($"{baseUrl}{path}", UriKind.Absolute);
    }

    private TimeSpan ComputeRetryDelay(
        HttpResponseMessage response,
        int attempt,
        DateTimeOffset deadlineUtc,
        HttpStatusCode statusCode,
        string? providerMessage = null)
    {
        var retryAfterSeconds = ExtractRetryAfterSeconds(response);
        if (retryAfterSeconds.HasValue)
        {
            var retryAfterDelay = TimeSpan.FromSeconds(retryAfterSeconds.Value);
            var remaining = deadlineUtc - DateTimeOffset.UtcNow;
            var minNextAttemptWindow = TimeSpan.FromSeconds(
                Math.Min(10, Math.Max(1, _settings.Gemini.PerAttemptTimeoutSeconds)));

            // If waiting for Retry-After leaves too little time for a real retry attempt,
            // fail fast with 503/429 instead of sleeping and blowing the total deadline with 504.
            if (retryAfterDelay + minNextAttemptWindow >= remaining)
            {
                ThrowExhaustedException(statusCode, retryAfterSeconds, providerMessage);
            }

            return retryAfterDelay;
        }

        return ComputeBackoffDelay(attempt, deadlineUtc, statusCode, providerMessage);
    }

    private TimeSpan ComputeBackoffDelay(
        int attempt,
        DateTimeOffset deadlineUtc,
        HttpStatusCode statusCode,
        string? providerMessage = null)
    {
        var baseMs = Math.Max(50, _settings.Gemini.BaseRetryDelayMs);
        var exponentialMs = baseMs * Math.Pow(2, attempt);
        // +/- 25% jitter
        var jitterFactor = 0.75 + (_randomNextDouble() * 0.5);
        var delay = TimeSpan.FromMilliseconds(exponentialMs * jitterFactor);

        var remaining = deadlineUtc - DateTimeOffset.UtcNow;
        if (delay >= remaining)
        {
            if (statusCode == HttpStatusCode.GatewayTimeout)
            {
                throw new CopilotTimeoutException("AI expedition generation exceeded the total request deadline.");
            }

            ThrowExhaustedException(statusCode, null, providerMessage);
        }

        return delay;
    }

    private static int? ExtractRetryAfterSeconds(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta.HasValue)
        {
            return Math.Max(1, (int)Math.Ceiling(retryAfter.Delta.Value.TotalSeconds));
        }

        if (retryAfter.Date.HasValue)
        {
            var delta = retryAfter.Date.Value - DateTimeOffset.UtcNow;
            return Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds));
        }

        return null;
    }

    private static bool IsRetryableStatusCode(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.TooManyRequests
            or HttpStatusCode.BadGateway
            or HttpStatusCode.GatewayTimeout;

    private static void ThrowExhaustedException(
        HttpStatusCode statusCode,
        int? retryAfterSeconds,
        string? providerMessage = null)
    {
        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            var rateMsg = string.IsNullOrWhiteSpace(providerMessage)
                ? "AI provider capacity or rate limit reached. Please wait and try again."
                : $"AI provider capacity or rate limit reached ({providerMessage}).";
            throw new CopilotRateLimitException(rateMsg, retryAfterSeconds);
        }

        var unavailableMsg = string.IsNullOrWhiteSpace(providerMessage)
            ? "AI provider is currently experiencing high demand (service unavailable). Please retry or create your trip manually."
            : $"AI provider is currently experiencing high demand: {providerMessage}";
        throw new CopilotUnavailableException(unavailableMsg);
    }

    private static (string Text, int? InputTokens, int? OutputTokens) ParseInteractionsEnvelope(string responseJson)
    {
        using var doc = JsonDocument.Parse(responseJson);
        var root = doc.RootElement;

        int? inputTokens = null;
        int? outputTokens = null;

        if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            inputTokens = TryGetInt(usage, "total_input_tokens") ?? TryGetInt(usage, "input_tokens");
            outputTokens = TryGetInt(usage, "total_output_tokens") ?? TryGetInt(usage, "output_tokens");
        }

        string? extractedText = null;

        // Primary Interactions API REST layout: steps[].content[].text
        if (root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
        {
            foreach (var step in steps.EnumerateArray())
            {
                if (step.TryGetProperty("content", out var contentArray) && contentArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var block in contentArray.EnumerateArray())
                    {
                        if (block.TryGetProperty("text", out var textElem) && textElem.ValueKind == JsonValueKind.String)
                        {
                            var textValue = textElem.GetString();
                            if (!string.IsNullOrWhiteSpace(textValue))
                            {
                                extractedText = textValue;
                            }
                        }
                    }
                }
            }
        }

        // Secondary / SDK-style Interactions API layout: outputs[].text
        if (string.IsNullOrWhiteSpace(extractedText) &&
            root.TryGetProperty("outputs", out var outputs) &&
            outputs.ValueKind == JsonValueKind.Array)
        {
            foreach (var output in outputs.EnumerateArray())
            {
                if (output.TryGetProperty("text", out var textElem) && textElem.ValueKind == JsonValueKind.String)
                {
                    var textValue = textElem.GetString();
                    if (!string.IsNullOrWhiteSpace(textValue))
                    {
                        extractedText = textValue;
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(extractedText))
        {
            throw new CopilotInvalidOutputException("AI provider response did not contain structured output text.");
        }

        return (extractedText, inputTokens, outputTokens);
    }

    private static int? TryGetInt(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var val))
        {
            return val;
        }

        return null;
    }

    internal static bool TryParseAndValidateRawDraft(
        string rawText,
        out AiRawExpeditionDraft? draft,
        out List<string> errors)
    {
        errors = [];
        draft = null;

        var cleaned = StripMarkdownCodeFence(rawText);

        try
        {
            draft = JsonSerializer.Deserialize<AiRawExpeditionDraft>(cleaned, JsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid JSON payload: {ex.Message}");
            return false;
        }

        if (draft is null)
        {
            errors.Add("Deserialized AI expedition draft was null.");
            return false;
        }

        if (draft.Metadata is null || string.IsNullOrWhiteSpace(draft.Metadata.Name))
        {
            errors.Add("Draft metadata.name is required.");
        }

        if (draft.Metadata is not null && draft.Metadata.EndDate < draft.Metadata.StartDate)
        {
            errors.Add("Draft metadata.endDate cannot be before startDate.");
        }

        if (draft.Stops is null || draft.Stops.Count == 0)
        {
            errors.Add("Draft must include at least 1 stop.");
        }
        else if (draft.Stops.Count > CopilotContractConstraints.MaxStops)
        {
            errors.Add($"Draft cannot exceed {CopilotContractConstraints.MaxStops} stops.");
        }
        else
        {
            for (var i = 0; i < draft.Stops.Count; i++)
            {
                var stop = draft.Stops[i];
                if (string.IsNullOrWhiteSpace(stop.DraftStopKey))
                    errors.Add($"stops[{i}].draftStopKey is required.");
                if (string.IsNullOrWhiteSpace(stop.Name))
                    errors.Add($"stops[{i}].name is required.");
                if (string.IsNullOrWhiteSpace(stop.SearchQuery))
                    errors.Add($"stops[{i}].searchQuery is required.");
                if (!Enum.IsDefined(stop.Category))
                    errors.Add($"stops[{i}].category is invalid.");
                if (stop.DepartureDate < stop.ArrivalDate)
                    errors.Add($"stops[{i}].departureDate cannot be before arrivalDate.");
            }
        }

        if (draft.BudgetAllocations?.NonFuelEstimates is not null)
        {
            foreach (var estimate in draft.BudgetAllocations.NonFuelEstimates)
            {
                if (estimate.Category == BudgetCategoryType.Fuel)
                {
                    errors.Add("AI draft nonFuelEstimates must not contain Fuel category.");
                }
                if (!Enum.IsDefined(estimate.Category))
                {
                    errors.Add("AI draft budget estimate category is invalid.");
                }
                if (estimate.EstimatedAmount < 0)
                {
                    errors.Add("AI draft budget estimate amount cannot be negative.");
                }
            }
        }

        return errors.Count == 0;
    }

    private static string StripMarkdownCodeFence(string input)
    {
        var trimmed = input.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline < 0)
        {
            return trimmed;
        }

        var withoutOpening = trimmed[(firstNewline + 1)..];
        var lastFence = withoutOpening.LastIndexOf("```", StringComparison.Ordinal);
        return lastFence >= 0 ? withoutOpening[..lastFence].Trim() : withoutOpening.Trim();
    }

    private static string BuildSystemInstruction() =>
        """
        You are RidePlanner's AI Expedition Copilot. Translate the rider's request into a structured JSON expedition proposal.
        Rules:
        1. Output valid JSON strictly matching the response schema. Do not include markdown or commentary.
        2. NEVER invent Google PlaceIds, street addresses, or latitude/longitude coordinates. Only provide realistic searchQuery and approximateLocation strings so RidePlanner's server can resolve real places.
        3. NEVER output fuel cost estimates or route distance claims; budgetAllocations.nonFuelEstimates must only use Accommodation, Food, TollsAndPermits, or Miscellaneous.
        4. Keep stop count between 1 and 25, sequence contiguous 1..N, and all stop/accommodation dates within metadata.startDate..metadata.endDate.
        5. Keep trip name 3-100 chars, description <= 500 chars, stop names <= 100 chars, notes <= 500 chars.
        """;

    private static string BuildGenerationPrompt(AiDraftGenerationRequest request)
    {
        var startDateHint = request.PreferredStartDate?.ToString("yyyy-MM-dd")
            ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)).ToString("yyyy-MM-dd");

        return $"""
            Rider request: {request.Prompt}

            Rider profile context:
            - Preferred currency: {request.PreferredCurrencyCode}
            - Distance unit: {request.PreferredDistanceUnit}
            - Default vehicle: {request.DefaultVehicleName ?? "Not specified"}
            - Suggested start date (if not specified in prompt): {startDateHint}
            - Target budget hint (in {request.PreferredCurrencyCode}): {(request.TargetBudget.HasValue ? request.TargetBudget.Value.ToString("0.##") : "Not specified")}
            """;
    }

    private static string BuildRefinementPrompt(AiDraftRefinementRequest request)
    {
        var draftJson = JsonSerializer.Serialize(request.CurrentDraft, JsonOptions);
        return $"""
            Refine the following JSON expedition draft according to the rider's instruction.
            Preserve unchanged draftStopKey values and itinerary dates unless the instruction requires changing them.
            Remember: never output PlaceIds, coordinates, or Fuel estimates.

            Rider instruction: {request.Instruction}
            Preferred currency: {request.PreferredCurrencyCode}

            Current draft JSON:
            {draftJson}
            """;
    }

    private static string BuildSchemaCorrectionPrompt(
        string originalInput,
        string invalidOutput,
        IReadOnlyList<string> validationErrors)
    {
        var errorSummary = string.Join("; ", validationErrors);
        return $"""
            Your previous JSON output failed schema/domain validation with these errors:
            {errorSummary}

            Original task:
            {originalInput}

            Previous invalid output:
            {invalidOutput}

            Return ONLY corrected valid JSON matching the schema with all errors fixed.
            """;
    }

    private static void AccumulateTokens(
        GeminiHttpAttemptResult attempt,
        ref int totalInputTokens,
        ref int totalOutputTokens,
        ref bool hasUsage)
    {
        if (attempt.InputTokens.HasValue || attempt.OutputTokens.HasValue)
        {
            hasUsage = true;
            totalInputTokens += attempt.InputTokens ?? 0;
            totalOutputTokens += attempt.OutputTokens ?? 0;
        }
    }

    private void LogTelemetry(
        string operation,
        long latencyMs,
        int retryCount,
        bool schemaCorrectionAttempted,
        int? inputTokens,
        int? outputTokens,
        string outcome)
    {
        // Privacy-safe telemetry: never logs API keys, raw prompts, or itinerary details.
        _logger.LogInformation(
            "Copilot LLM call completed: Operation={Operation}, Provider={Provider}, Model={Model}, LatencyMs={LatencyMs}, RetryCount={RetryCount}, SchemaCorrectionAttempted={SchemaCorrectionAttempted}, InputTokens={InputTokens}, OutputTokens={OutputTokens}, Outcome={Outcome}",
            operation,
            ProviderName,
            _settings.Gemini.Model,
            latencyMs,
            retryCount,
            schemaCorrectionAttempted,
            inputTokens,
            outputTokens,
            outcome);
    }

    private static (string Reply, string? SuggestedAction, string? SuggestedActionKind) ParseAdvisoryReply(
        string rawText,
        bool hasCurrentDraft,
        bool hasPersistedTrip)
    {
        var cleaned = StripMarkdownCodeFence(rawText);
        try
        {
            var envelope = JsonSerializer.Deserialize<AdvisoryReplyEnvelope>(cleaned, JsonOptions);
            if (envelope is not null && !string.IsNullOrWhiteSpace(envelope.Reply))
            {
                if (hasPersistedTrip)
                {
                    return (envelope.Reply.Trim(), null, null);
                }

                var action = string.IsNullOrWhiteSpace(envelope.SuggestedAction)
                    ? null
                    : envelope.SuggestedAction.Trim();
                var kind = action is null
                    ? null
                    : hasCurrentDraft ? "Refine" : "Prompt";
                return (envelope.Reply.Trim(), action, kind);
            }
        }
        catch (JsonException)
        {
            // Fall back cleanly to plain advisory prose if schema wrapper was skipped.
        }

        var plainReply = string.IsNullOrWhiteSpace(cleaned)
            ? "I couldn't formulate a clear recommendation for that question. Try asking with a bit more route or day context."
            : cleaned;
        return (plainReply, null, null);
    }

    private static string BuildAdvisorySystemInstruction() =>
        """
        You are RidePlanner's AI Expedition Advisor helping a rider evaluate feasibility, daily pacing, riding fatigue, buffer days, seasonal conditions, gear, and lodging strategy BEFORE drafting, DURING draft review, OR WHILE editing an existing saved expedition.
        Rules:
        1. Output valid JSON strictly matching the advisory response schema (`reply`, `suggestedAction`, `suggestedActionKind`).
        2. Give concise, practical, realistic road-trip and motorcycle advice (short paragraphs or bullet points inside `reply`).
        3. NEVER invent Google PlaceIds or exact street addresses, and NEVER contradict RidePlanner's authoritative trip/route/budget numbers when provided in context.
        4. When advising on a pre-draft prompt or unapproved draft and suggesting a concrete change, put a crisp 1-sentence instruction in `suggestedAction` and set `suggestedActionKind` to `Refine` (if a current draft exists) or `Prompt` (if no draft exists yet). When advising on an already-saved expedition, set `suggestedAction` to empty and `suggestedActionKind` = `None` (mention which Cockpit tab to update inside `reply`).
        """;

    private static string BuildDiscussionPrompt(AiPlanDiscussionRequest request)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Rider context:");
        sb.AppendLine($"- Preferred currency: {request.PreferredCurrencyCode}");
        sb.AppendLine($"- Distance unit: {request.PreferredDistanceUnit}");
        sb.AppendLine($"- Default vehicle: {request.DefaultVehicleName ?? "Not specified"}");
        if (request.DefaultFuelEfficiencyKmPerLitre.HasValue)
        {
            sb.AppendLine($"- Default mileage: {request.DefaultFuelEfficiencyKmPerLitre.Value:0.#} km/L");
        }

        if (!string.IsNullOrWhiteSpace(request.CurrentPrompt))
        {
            sb.AppendLine();
            sb.AppendLine($"Current prompt in composer: {request.CurrentPrompt}");
        }

        if (request.CurrentDraft is not null)
        {
            var draft = request.CurrentDraft;
            var totalDays = Math.Max(1, draft.Metadata.EndDate.DayNumber - draft.Metadata.StartDate.DayNumber + 1);
            sb.AppendLine();
            sb.AppendLine($"Current expedition draft summary (v{draft.Revision}):");
            sb.AppendLine($"- Title: {draft.Metadata.Name}");
            sb.AppendLine($"- Dates: {draft.Metadata.StartDate:yyyy-MM-dd} to {draft.Metadata.EndDate:yyyy-MM-dd} ({totalDays} day(s))");
            if (draft.FuelContext.AuthoritativeRouteDistanceKm.HasValue)
            {
                sb.AppendLine($"- Authoritative route distance: {draft.FuelContext.AuthoritativeRouteDistanceKm.Value:0.#} km");
            }
            else
            {
                sb.AppendLine($"- Authoritative route distance status: {draft.FuelContext.Status}");
            }

            if (draft.Stops.Count > 0)
            {
                sb.AppendLine("- Stops:");
                foreach (var stop in draft.Stops.OrderBy(s => s.Sequence))
                {
                    sb.AppendLine($"  {stop.Sequence}. Day {stop.DayNumber}: {stop.Name} [{stop.Category}] ({stop.ResolutionStatus})");
                }
            }
        }

        if (request.PersistedTrip is not null)
        {
            var saved = request.PersistedTrip;
            var totalDays = Math.Max(1, saved.EndDate.DayNumber - saved.StartDate.DayNumber + 1);
            sb.AppendLine();
            sb.AppendLine($"Saved expedition currently being viewed/edited in RidePlanner:");
            sb.AppendLine($"- Title: {saved.Name} (Status: {saved.Status})");
            sb.AppendLine($"- Dates: {saved.StartDate:yyyy-MM-dd} to {saved.EndDate:yyyy-MM-dd} ({totalDays} day(s))");
            if (!string.IsNullOrWhiteSpace(saved.Description))
            {
                sb.AppendLine($"- Notes: {saved.Description}");
            }

            if (saved.Stops.Count > 0)
            {
                sb.AppendLine("- Stops in Itinerary:");
                foreach (var stop in saved.Stops.OrderBy(s => s.DisplayOrder))
                {
                    sb.AppendLine($"  {stop.DisplayOrder}. {stop.Name} [{stop.Category}] ({stop.ArrivalDate:yyyy-MM-dd} to {stop.DepartureDate:yyyy-MM-dd}) — {stop.FormattedAddress}");
                }
            }
            else
            {
                sb.AppendLine("- Stops in Itinerary: None added yet.");
            }

            if (saved.AccommodationNames.Count > 0)
            {
                sb.AppendLine($"- Saved Lodging ({saved.AccommodationNames.Count}): {string.Join(", ", saved.AccommodationNames)}");
            }

            if (saved.Budget is not null)
            {
                sb.AppendLine($"- Budget ({request.PreferredCurrencyCode}): Target={saved.Budget.TargetBudget:0.##}, Planned Estimates={saved.Budget.EstimatedCost:0.##}, Actual Logged Expenses={saved.Budget.ActualCost:0.##}");
            }

            sb.AppendLine($"- Gear Checklist: {saved.Checklist.CompletedItems}/{saved.Checklist.TotalItems} completed ({saved.Checklist.RequiredRemainingItems} required item(s) still remaining)");
        }

        if (request.History.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Recent discussion history:");
            foreach (var turn in request.History.TakeLast(12))
            {
                var speaker = string.Equals(turn.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "Copilot" : "Rider";
                sb.AppendLine($"{speaker}: {turn.Content}");
            }
        }

        sb.AppendLine();
        sb.AppendLine($"Rider's latest question: {request.Message}");
        return sb.ToString();
    }

    private sealed record AdvisoryReplyEnvelope(
        string Reply,
        string? SuggestedAction,
        string? SuggestedActionKind);

    private sealed record GeminiHttpAttemptResult(
        string RawText,
        int RetryCount,
        int? InputTokens,
        int? OutputTokens);
}
