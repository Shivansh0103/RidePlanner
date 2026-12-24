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
    private readonly GeminiModelCooldownTracker _cooldownTracker;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly Func<double> _randomNextDouble;

    public GeminiExpeditionDraftGenerator(
        HttpClient httpClient,
        IOptions<CopilotSettings> settings,
        ILogger<GeminiExpeditionDraftGenerator> logger,
        GeminiModelCooldownTracker? cooldownTracker = null)
        : this(httpClient, settings, logger, Task.Delay, Random.Shared.NextDouble, cooldownTracker)
    {
    }

    internal GeminiExpeditionDraftGenerator(
        HttpClient httpClient,
        IOptions<CopilotSettings> settings,
        ILogger<GeminiExpeditionDraftGenerator> logger,
        Func<TimeSpan, CancellationToken, Task> delayAsync,
        Func<double> randomNextDouble,
        GeminiModelCooldownTracker? cooldownTracker = null)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
        _cooldownTracker = cooldownTracker ?? new GeminiModelCooldownTracker();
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
        var modelUsed = _settings.Gemini.Model;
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
            modelUsed = attempt.ModelUsed;
            var (reply, suggestedAction, suggestedKind, rawProposedEdits) = ParseAdvisoryReply(
                attempt.RawText,
                request.CurrentDraft is not null,
                request.PersistedTrip);

            LogTelemetry(
                operation: "Discuss",
                modelUsed: modelUsed,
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
                modelUsed,
                totalRetries,
                attempt.InputTokens,
                attempt.OutputTokens,
                rawProposedEdits);
        }
        catch (CopilotRateLimitException)
        {
            LogTelemetry("Discuss", modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "429");
            throw;
        }
        catch (CopilotUnavailableException)
        {
            LogTelemetry("Discuss", modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "503");
            throw;
        }
        catch (CopilotTimeoutException)
        {
            LogTelemetry("Discuss", modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "504");
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTelemetry("Discuss", modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, false, null, null, "504");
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
        var preferredModel = string.Equals(operation, "Generate", StringComparison.OrdinalIgnoreCase) &&
                             !string.IsNullOrWhiteSpace(_settings.Gemini.GenerateModel)
            ? _settings.Gemini.GenerateModel.Trim()
            : null;
        var modelUsed = preferredModel ?? _settings.Gemini.Model;

        try
        {
            var firstAttempt = await SendWithRetriesAsync(
                inputText,
                deadlineUtc,
                totalCts.Token,
                cancellationToken,
                preferredModelOverride: preferredModel);

            totalRetries += firstAttempt.RetryCount;
            modelUsed = firstAttempt.ModelUsed;
            AccumulateTokens(firstAttempt, ref totalInputTokens, ref totalOutputTokens, ref hasUsage);

            if (TryParseAndValidateRawDraft(firstAttempt.RawText, out var draft, out var parseErrors))
            {
                LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                    hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "Success");

                return new AiDraftGenerationResult(
                    draft!,
                    ProviderName,
                    modelUsed,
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
                cancellationToken,
                preferredModelOverride: preferredModel);

            totalRetries += correctionAttempt.RetryCount;
            modelUsed = correctionAttempt.ModelUsed;
            AccumulateTokens(correctionAttempt, ref totalInputTokens, ref totalOutputTokens, ref hasUsage);

            if (TryParseAndValidateRawDraft(correctionAttempt.RawText, out var correctedDraft, out var correctedErrors))
            {
                LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                    hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "SuccessAfterSchemaCorrection");

                return new AiDraftGenerationResult(
                    correctedDraft!,
                    ProviderName,
                    modelUsed,
                    totalRetries,
                    SchemaCorrectionAttempted: true,
                    hasUsage ? totalInputTokens : null,
                    hasUsage ? totalOutputTokens : null);
            }

            LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "422");

            throw new CopilotInvalidOutputException(
                "AI returned an expedition structure that failed validation after schema correction.",
                new Dictionary<string, string[]> { ["aiOutput"] = correctedErrors.ToArray() });
        }
        catch (CopilotRateLimitException)
        {
            LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "429");
            throw;
        }
        catch (CopilotUnavailableException)
        {
            LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "503");
            throw;
        }
        catch (CopilotTimeoutException)
        {
            LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
                hasUsage ? totalInputTokens : null, hasUsage ? totalOutputTokens : null, "504");
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTelemetry(operation, modelUsed, stopwatch.ElapsedMilliseconds, totalRetries, schemaCorrectionAttempted,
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
        JsonElement? responseSchemaOverride = null,
        string? preferredModelOverride = null)
    {
        var maxRetries = Math.Max(0, _settings.Gemini.MaxRetries);
        var endpointUri = BuildEndpointUri();
        var candidates = _cooldownTracker.OrderCandidatesByHealth(BuildModelCandidates(preferredModelOverride));
        var modelIndex = 0;
        var untriedFailovers = candidates.Count - 1;
        var attemptedModels = new List<string>(candidates.Count);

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

            var activeModel = candidates[modelIndex];
            if (!attemptedModels.Contains(activeModel, StringComparer.OrdinalIgnoreCase))
            {
                attemptedModels.Add(activeModel);
            }

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(totalToken);
            attemptCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _settings.Gemini.PerAttemptTimeoutSeconds)));

            HttpResponseMessage? response = null;
            try
            {
                using var httpRequest = BuildHttpRequest(
                    endpointUri,
                    activeModel,
                    inputText,
                    systemInstructionOverride,
                    responseSchemaOverride);
                response = await _httpClient.SendAsync(httpRequest, attemptCts.Token);

                if (response.IsSuccessStatusCode)
                {
                    _cooldownTracker.RecordSuccess(activeModel);
                    var responseJson = await response.Content.ReadAsStringAsync(attemptCts.Token);
                    var parsed = ParseInteractionsEnvelope(responseJson);
                    return new GeminiHttpAttemptResult(
                        parsed.Text,
                        activeModel,
                        attempt,
                        parsed.InputTokens,
                        parsed.OutputTokens);
                }

                var statusCode = response.StatusCode;
                var providerMessage = await ReadSafeProviderErrorMessageAsync(response, attemptCts.Token);
                _logger.LogWarning(
                    "Gemini request failed with HTTP {StatusCode} on model {Model}. ProviderError={ProviderError}",
                    (int)statusCode,
                    activeModel,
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

                RecordModelTransientFailure(activeModel, (int)statusCode);

                if (attempt == maxRetries)
                {
                    ThrowExhaustedException(statusCode, ExtractRetryAfterSeconds(response), providerMessage, attemptedModels);
                }

                var rotated = TryAdvanceModel(candidates, ref modelIndex, deadlineUtc, (int)statusCode);
                if (rotated && untriedFailovers > 0)
                {
                    untriedFailovers--;
                    await _delayAsync(TimeSpan.FromMilliseconds(150), totalToken);
                    continue;
                }

                var delay = ComputeRetryDelay(response, attempt, deadlineUtc, statusCode, providerMessage, attemptedModels);
                await _delayAsync(delay, totalToken);
            }
            catch (HttpRequestException) when (attempt < maxRetries)
            {
                RecordModelTransientFailure(activeModel, 503);
                var rotated = TryAdvanceModel(candidates, ref modelIndex, deadlineUtc, 503);
                if (rotated && untriedFailovers > 0)
                {
                    untriedFailovers--;
                    await _delayAsync(TimeSpan.FromMilliseconds(150), totalToken);
                    continue;
                }

                var delay = ComputeBackoffDelay(attempt, deadlineUtc, HttpStatusCode.ServiceUnavailable, null, attemptedModels);
                await _delayAsync(delay, totalToken);
            }
            catch (HttpRequestException)
            {
                RecordModelTransientFailure(activeModel, 503);
                throw new CopilotUnavailableException("Unable to reach the AI provider after bounded retries.");
            }
            catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && !totalToken.IsCancellationRequested && attempt < maxRetries)
            {
                // Per-attempt timeout only; total deadline still has budget.
                RecordModelTransientFailure(activeModel, 504);
                var rotated = TryAdvanceModel(candidates, ref modelIndex, deadlineUtc, 504);
                if (rotated && untriedFailovers > 0)
                {
                    untriedFailovers--;
                    await _delayAsync(TimeSpan.FromMilliseconds(150), totalToken);
                    continue;
                }

                var delay = ComputeBackoffDelay(attempt, deadlineUtc, HttpStatusCode.GatewayTimeout, null, attemptedModels);
                await _delayAsync(delay, totalToken);
            }
            catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
            {
                RecordModelTransientFailure(activeModel, 504);
                throw new CopilotTimeoutException("AI expedition generation timed out.");
            }
            finally
            {
                response?.Dispose();
            }
        }

        throw new CopilotUnavailableException("AI provider is temporarily unavailable.");
    }

    private IReadOnlyList<string> BuildModelCandidates(string? preferredModelOverride = null)
    {
        var candidates = new List<string>();

        static void AddUnique(List<string> list, string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return;
            }

            var trimmed = candidate.Trim();
            if (!list.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(trimmed);
            }
        }

        AddUnique(candidates, preferredModelOverride);

        var primary = _settings.Gemini.Model?.Trim() ?? string.Empty;
        AddUnique(candidates, primary);

        var configuredFallback = _settings.Gemini.FallbackModel;
        if (!string.IsNullOrWhiteSpace(configuredFallback))
        {
            var trimmedFallback = configuredFallback.Trim();
            if (!string.Equals(trimmedFallback, primary, StringComparison.OrdinalIgnoreCase))
            {
                AddUnique(candidates, trimmedFallback);
            }
            else if (!string.Equals(primary, "gemini-3.5-flash-lite", StringComparison.OrdinalIgnoreCase))
            {
                // If a developer overrode Model to the default fallback (e.g. gemini-3.6-flash via user-secrets),
                // fail over cleanly to gemini-3.5-flash-lite so high-demand bursts still recover.
                AddUnique(candidates, "gemini-3.5-flash-lite");
            }
        }

        if (_settings.Gemini.FallbackModels is { Count: > 0 })
        {
            foreach (var extra in _settings.Gemini.FallbackModels)
            {
                AddUnique(candidates, extra);
            }
        }

        return candidates;
    }

    private bool TryAdvanceModel(
        IReadOnlyList<string> candidates,
        ref int modelIndex,
        DateTimeOffset deadlineUtc,
        int statusCode)
    {
        if (candidates.Count <= 1)
        {
            return false;
        }

        if (deadlineUtc - DateTimeOffset.UtcNow < TimeSpan.FromSeconds(2))
        {
            return false;
        }

        var previousModel = candidates[modelIndex];
        modelIndex = (modelIndex + 1) % candidates.Count;
        var nextModel = candidates[modelIndex];

        _logger.LogInformation(
            "Rotating Copilot Gemini model from {PrimaryModel} to {FallbackModel} after HTTP {StatusCode}.",
            previousModel,
            nextModel,
            statusCode);

        return true;
    }

    private void RecordModelTransientFailure(string model, int statusCode)
    {
        var threshold = Math.Max(1, _settings.Gemini.ModelCooldownFailureThreshold);
        var cooldownSeconds = Math.Max(0, _settings.Gemini.ModelCooldownSeconds);
        if (cooldownSeconds == 0)
        {
            return;
        }

        var enteredCooldown = _cooldownTracker.RecordTransientFailure(
            model,
            threshold,
            TimeSpan.FromSeconds(cooldownSeconds));

        if (enteredCooldown)
        {
            _logger.LogWarning(
                "Gemini model {Model} entered a {CooldownSeconds}s cooldown after {Threshold} consecutive transient failures (last HTTP {StatusCode}).",
                model,
                cooldownSeconds,
                threshold,
                statusCode);
        }
    }

    private HttpRequestMessage BuildHttpRequest(
        Uri endpointUri,
        string model,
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
            model,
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
        string? providerMessage = null,
        IReadOnlyCollection<string>? attemptedModels = null)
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
                ThrowExhaustedException(statusCode, retryAfterSeconds, providerMessage, attemptedModels);
            }

            return retryAfterDelay;
        }

        return ComputeBackoffDelay(attempt, deadlineUtc, statusCode, providerMessage, attemptedModels);
    }

    private TimeSpan ComputeBackoffDelay(
        int attempt,
        DateTimeOffset deadlineUtc,
        HttpStatusCode statusCode,
        string? providerMessage = null,
        IReadOnlyCollection<string>? attemptedModels = null)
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

            ThrowExhaustedException(statusCode, null, providerMessage, attemptedModels);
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
        string? providerMessage = null,
        IReadOnlyCollection<string>? attemptedModels = null)
    {
        var triedNote = attemptedModels is { Count: > 1 }
            ? $" (tried {string.Join(", ", attemptedModels)})"
            : string.Empty;

        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            var rateMsg = string.IsNullOrWhiteSpace(providerMessage)
                ? $"AI provider capacity or rate limit reached{triedNote}. Please wait and try again."
                : $"AI provider capacity or rate limit reached{triedNote}: {providerMessage}";
            throw new CopilotRateLimitException(rateMsg, retryAfterSeconds);
        }

        var unavailableMsg = string.IsNullOrWhiteSpace(providerMessage)
            ? $"AI provider is currently experiencing high demand{triedNote} (service unavailable). Please retry or create your trip manually."
            : $"AI provider is currently experiencing high demand{triedNote}: {providerMessage}";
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
        2. NEVER invent Google PlaceIds, street addresses, or latitude/longitude coordinates. Write specific, searchable `searchQuery` strings that include place name + town/city/highway + state/country (e.g. "Highway King Neemrana, NH-48, Rajasthan, India" instead of generic "breakfast dhaba").
        3. NEVER output fuel cost estimates or route distance claims; budgetAllocations.nonFuelEstimates must only use Accommodation, Food, TollsAndPermits, or Miscellaneous.
        4. NEVER choose dates earlier than Today's date provided in the prompt. If the rider does not specify dates, use the Suggested Start Date; if they say "this weekend" / "next weekend", calculate from Today's date.
        5. Generate a RICH, realistic, day-by-day itinerary — NEVER just origin and destination cities! Aim for 3–5 meaningful stops per day (minimum 5–8 stops for a 2-day trip, 8–14 stops for 3–4 days, capped at 25 total):
           - Origin departure checkpoint (`Checkpoint`, e.g. early morning rollout note).
           - En-route highway breakfast/tea/rest halts (`Food` / `Break` / `Fuel` for longer rides).
           - Key destination sights, forts, monuments, viewpoints, or scenic stretches (`Attraction`) spread realistically across morning, afternoon, and sunset.
           - Overnight stay anchor (`Hotel`) paired with a matching entry in `accommodations` (with bike-parking/location notes when riding a motorcycle).
           - For round-trips/loops or return-day itineraries, include the return city as the final stop with a unique `draftStopKey`.
        6. When the prompt mentions a motorcycle/bike ride, add rider-practical notes (departure timing to beat traffic, fuel/hydration break spacing, safe parking, closure days like Taj Mahal closed on Fridays).
        7. Include realistic non-fuel budget estimates (Accommodation, Food, TollsAndPermits, Miscellaneous) and a concise practical checklist grouped into relevant categories (Documents, Riding Gear, Bike & Emergency, Clothing).
        8. Keep stop count between 1 and 25, sequence contiguous 1..N, unique `draftStopKey` values, all stop/accommodation dates within metadata.startDate..metadata.endDate, trip name 3-100 chars, description <= 500 chars, stop names <= 100 chars, notes <= 500 chars.
        """;

    private static string BuildGenerationPrompt(AiDraftGenerationRequest request)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDateHint = request.PreferredStartDate is { } preferred && preferred >= today
            ? preferred.ToString("yyyy-MM-dd")
            : today.AddDays(14).ToString("yyyy-MM-dd");

        return $"""
            Today's date (UTC): {today:dddd, yyyy-MM-dd}
            Rider request: {request.Prompt}

            Rider profile context:
            - Preferred currency: {request.PreferredCurrencyCode}
            - Distance unit: {request.PreferredDistanceUnit}
            - Default vehicle: {request.DefaultVehicleName ?? "Not specified"}
            - Suggested start date (use if no dates specified; never pick dates before {today:yyyy-MM-dd}): {startDateHint}
            - Target budget hint (in {request.PreferredCurrencyCode}): {(request.TargetBudget.HasValue ? request.TargetBudget.Value.ToString("0.##") : "Not specified")}
            """;
    }

    private static string BuildRefinementPrompt(AiDraftRefinementRequest request)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var draftJson = JsonSerializer.Serialize(request.CurrentDraft, JsonOptions);
        return $"""
            Today's date (UTC): {today:dddd, yyyy-MM-dd}
            Refine the following JSON expedition draft according to the rider's instruction.
            Preserve unchanged draftStopKey values and itinerary dates unless the instruction requires changing them.
            When the rider asks to add sights, stops, or make a day richer, include 3–5 specific, well-paced stops rather than just 1 generic place.
            Remember: never output PlaceIds, coordinates, Fuel estimates, or unintended past dates.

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
        string modelUsed,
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
            modelUsed,
            latencyMs,
            retryCount,
            schemaCorrectionAttempted,
            inputTokens,
            outputTokens,
            outcome);
    }

    internal static (string Reply, string? SuggestedAction, string? SuggestedActionKind, AiRawProposedTripEdits? RawEdits) ParseAdvisoryReply(
        string rawText,
        bool hasCurrentDraft,
        AiPersistedTripContext? persistedTrip)
    {
        var cleaned = StripMarkdownCodeFence(rawText);
        try
        {
            var envelope = JsonSerializer.Deserialize<AdvisoryReplyEnvelope>(cleaned, JsonOptions);
            if (envelope is not null && !string.IsNullOrWhiteSpace(envelope.Reply))
            {
                if (persistedTrip is not null)
                {
                    var normalizedEdits = NormalizeRawProposedEdits(envelope.ProposedEdits, persistedTrip);
                    return (envelope.Reply.Trim(), null, null, normalizedEdits);
                }

                var action = string.IsNullOrWhiteSpace(envelope.SuggestedAction)
                    ? null
                    : envelope.SuggestedAction.Trim();
                var kind = action is null
                    ? null
                    : hasCurrentDraft ? "Refine" : "Prompt";
                return (envelope.Reply.Trim(), action, kind, null);
            }
        }
        catch (JsonException)
        {
            // Fall back cleanly to plain advisory prose if schema wrapper was skipped.
        }

        var plainReply = string.IsNullOrWhiteSpace(cleaned)
            ? "I couldn't formulate a clear recommendation for that question. Try asking with a bit more route or day context."
            : cleaned;
        return (plainReply, null, null, null);
    }

    private static AiRawProposedTripEdits? NormalizeRawProposedEdits(
        RawProposedTripEditsEnvelope? raw,
        AiPersistedTripContext persistedTrip)
    {
        if (raw is null)
        {
            return null;
        }

        AiRawTripMetadataEdit? meta = null;
        if (raw.MetadataUpdate is not null)
        {
            var name = string.IsNullOrWhiteSpace(raw.MetadataUpdate.UpdatedName)
                ? null
                : raw.MetadataUpdate.UpdatedName.Trim();
            var desc = string.IsNullOrWhiteSpace(raw.MetadataUpdate.UpdatedDescription)
                ? null
                : raw.MetadataUpdate.UpdatedDescription.Trim();
            DateOnly? start = DateOnly.TryParse(raw.MetadataUpdate.UpdatedStartDate, out var parsedStart)
                ? parsedStart
                : null;
            DateOnly? end = DateOnly.TryParse(raw.MetadataUpdate.UpdatedEndDate, out var parsedEnd)
                ? parsedEnd
                : null;

            if (name is not null || desc is not null || start.HasValue || end.HasValue)
            {
                meta = new AiRawTripMetadataEdit(name, desc, start, end);
            }
        }

        var stops = (raw.StopsToAdd ?? [])
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Name) && !string.IsNullOrWhiteSpace(s.SearchQuery))
            .Take(5)
            .Select((s, idx) =>
            {
                var arr = DateOnly.TryParse(s.ArrivalDate, out var a) ? a : persistedTrip.StartDate;
                var dep = DateOnly.TryParse(s.DepartureDate, out var d) ? d : arr;
                var cat = Enum.TryParse<TripStopCategory>(s.Category, ignoreCase: true, out var parsedCat) &&
                          Enum.IsDefined(parsedCat)
                    ? parsedCat
                    : TripStopCategory.Checkpoint;
                return new AiRawProposedStopAddition(
                    DraftStopKey: string.IsNullOrWhiteSpace(s.DraftStopKey) ? $"add-stop-{idx + 1}" : s.DraftStopKey.Trim(),
                    DayNumber: Math.Max(1, s.DayNumber),
                    Name: s.Name!.Trim(),
                    SearchQuery: s.SearchQuery!.Trim(),
                    ApproximateLocation: string.IsNullOrWhiteSpace(s.ApproximateLocation) ? null : s.ApproximateLocation.Trim(),
                    Category: cat,
                    ArrivalDate: arr,
                    DepartureDate: dep < arr ? arr : dep,
                    Notes: string.IsNullOrWhiteSpace(s.Notes) ? null : s.Notes.Trim(),
                    InsertAfterDisplayOrder: s.InsertAfterDisplayOrder);
            })
            .ToList();

        var reordered = (raw.ReorderedStops ?? [])
            .Where(r => r is not null && Guid.TryParse(r.StopId, out _) && r.NewDisplayOrder > 0)
            .Select(r => new AiRawProposedStopOrderItem(
                StopId: Guid.Parse(r.StopId!),
                Name: string.IsNullOrWhiteSpace(r.Name) ? "Stop" : r.Name.Trim(),
                NewDisplayOrder: r.NewDisplayOrder))
            .OrderBy(r => r.NewDisplayOrder)
            .ToList();

        var estimates = (raw.NonFuelEstimatesToAdd ?? [])
            .Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Name) && e.EstimatedAmount >= 0m)
            .Take(5)
            .Select(e =>
            {
                var cat = Enum.TryParse<BudgetCategoryType>(e.Category, ignoreCase: true, out var parsedCat) &&
                          Enum.IsDefined(parsedCat) &&
                          parsedCat != BudgetCategoryType.Fuel
                    ? parsedCat
                    : BudgetCategoryType.Miscellaneous;
                return new AiRawBudgetEstimate(
                    cat,
                    e.Name!.Trim(),
                    Math.Round(e.EstimatedAmount, 2, MidpointRounding.AwayFromZero));
            })
            .ToList();

        var checklist = (raw.ChecklistItemsToAdd ?? [])
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.CategoryName) && !string.IsNullOrWhiteSpace(c.Title))
            .Take(10)
            .Select(c => new AiRawProposedChecklistItem(
                c.CategoryName!.Trim(),
                c.Title!.Trim(),
                c.IsRequired))
            .ToList();

        var stopsToUpdate = (raw.StopsToUpdate ?? [])
            .Where(s => s is not null && Guid.TryParse(s.StopId, out _))
            .Take(10)
            .Select(s =>
            {
                TripStopCategory? cat = null;
                if (!string.IsNullOrWhiteSpace(s.UpdatedCategory) &&
                    Enum.TryParse<TripStopCategory>(s.UpdatedCategory, ignoreCase: true, out var parsedCat) &&
                    Enum.IsDefined(parsedCat))
                {
                    cat = parsedCat;
                }

                DateOnly? arr = DateOnly.TryParse(s.UpdatedArrivalDate, out var parsedArr) ? parsedArr : null;
                DateOnly? dep = DateOnly.TryParse(s.UpdatedDepartureDate, out var parsedDep) ? parsedDep : null;

                return new AiRawProposedStopUpdate(
                    StopId: Guid.Parse(s.StopId!),
                    UpdatedName: string.IsNullOrWhiteSpace(s.UpdatedName) ? null : s.UpdatedName.Trim(),
                    UpdatedCategory: cat,
                    UpdatedArrivalDate: arr,
                    UpdatedDepartureDate: dep,
                    UpdatedNotes: s.UpdatedNotes is null ? null : s.UpdatedNotes.Trim(),
                    NewLocationQuery: string.IsNullOrWhiteSpace(s.NewLocationQuery) ? null : s.NewLocationQuery.Trim(),
                    ApproximateLocation: string.IsNullOrWhiteSpace(s.ApproximateLocation) ? null : s.ApproximateLocation.Trim());
            })
            .Where(s =>
                s.UpdatedName is not null ||
                s.UpdatedCategory.HasValue ||
                s.UpdatedArrivalDate.HasValue ||
                s.UpdatedDepartureDate.HasValue ||
                s.UpdatedNotes is not null ||
                s.NewLocationQuery is not null)
            .ToList();

        var stopsToRemove = (raw.StopsToRemove ?? [])
            .Where(s => s is not null && Guid.TryParse(s.StopId, out _))
            .Take(10)
            .Select(s => new AiRawProposedStopRemoval(
                StopId: Guid.Parse(s.StopId!),
                Name: string.IsNullOrWhiteSpace(s.Name) ? null : s.Name.Trim(),
                Reason: string.IsNullOrWhiteSpace(s.Reason) ? null : s.Reason.Trim()))
            .ToList();

        var budgetUpdates = (raw.BudgetEstimatesToUpdate ?? [])
            .Where(b => b is not null && Guid.TryParse(b.EstimateId, out _))
            .Take(10)
            .Select(b => new AiRawProposedBudgetEstimateUpdate(
                EstimateId: Guid.Parse(b.EstimateId!),
                UpdatedName: string.IsNullOrWhiteSpace(b.UpdatedName) ? null : b.UpdatedName.Trim(),
                UpdatedAmount: b.UpdatedAmount.HasValue && b.UpdatedAmount.Value >= 0m
                    ? Math.Round(b.UpdatedAmount.Value, 2, MidpointRounding.AwayFromZero)
                    : null))
            .Where(b => b.UpdatedName is not null || b.UpdatedAmount.HasValue)
            .ToList();

        var budgetRemovals = (raw.BudgetEstimatesToRemove ?? [])
            .Where(b => b is not null && Guid.TryParse(b.EstimateId, out _))
            .Take(10)
            .Select(b => new AiRawProposedBudgetEstimateRemoval(
                EstimateId: Guid.Parse(b.EstimateId!),
                Name: string.IsNullOrWhiteSpace(b.Name) ? null : b.Name.Trim()))
            .ToList();

        var checklistRemovals = (raw.ChecklistItemsToRemove ?? [])
            .Where(c => c is not null && Guid.TryParse(c.ItemId, out _))
            .Take(20)
            .Select(c => new AiRawProposedChecklistItemRemoval(
                ItemId: Guid.Parse(c.ItemId!),
                Title: string.IsNullOrWhiteSpace(c.Title) ? null : c.Title.Trim()))
            .ToList();

        var accommodationsToAdd = (raw.AccommodationsToAdd ?? [])
            .Where(a => a is not null &&
                        Enum.TryParse<AccommodationType>(a.Type, ignoreCase: true, out var t) &&
                        Enum.IsDefined(t) &&
                        a.EstimatedCost >= 0m)
            .Take(5)
            .Select(a =>
            {
                Guid? tripStopId = Guid.TryParse(a.TripStopId, out var parsedStopId) ? parsedStopId : null;
                var linkedKey = string.IsNullOrWhiteSpace(a.LinkedDraftStopKey) ? null : a.LinkedDraftStopKey.Trim();
                var checkIn = DateOnly.TryParse(a.CheckInDate, out var ci) ? ci : persistedTrip.StartDate;
                var checkOut = DateOnly.TryParse(a.CheckOutDate, out var co) && co > checkIn ? co : checkIn.AddDays(1);
                var accType = Enum.Parse<AccommodationType>(a.Type!, ignoreCase: true);

                return new AiRawProposedAccommodationAdd(
                    TripStopId: tripStopId,
                    LinkedDraftStopKey: linkedKey,
                    Type: accType,
                    CheckInDate: checkIn,
                    CheckOutDate: checkOut,
                    EstimatedCost: Math.Round(a.EstimatedCost, 2, MidpointRounding.AwayFromZero),
                    BookingNotes: string.IsNullOrWhiteSpace(a.BookingNotes) ? null : a.BookingNotes.Trim());
            })
            .Where(a => a.TripStopId.HasValue || a.LinkedDraftStopKey is not null)
            .ToList();

        if (meta is null &&
            stops.Count == 0 &&
            estimates.Count == 0 &&
            checklist.Count == 0 &&
            reordered.Count == 0 &&
            stopsToUpdate.Count == 0 &&
            stopsToRemove.Count == 0 &&
            budgetUpdates.Count == 0 &&
            budgetRemovals.Count == 0 &&
            checklistRemovals.Count == 0 &&
            accommodationsToAdd.Count == 0)
        {
            return null;
        }

        var summary = string.IsNullOrWhiteSpace(raw.Summary)
            ? "Proposed expedition updates ready for review"
            : raw.Summary.Trim();

        return new AiRawProposedTripEdits(
            summary,
            meta,
            stops,
            estimates,
            checklist,
            reordered,
            stopsToUpdate.Count > 0 ? stopsToUpdate : null,
            stopsToRemove.Count > 0 ? stopsToRemove : null,
            budgetUpdates.Count > 0 ? budgetUpdates : null,
            budgetRemovals.Count > 0 ? budgetRemovals : null,
            checklistRemovals.Count > 0 ? checklistRemovals : null,
            accommodationsToAdd.Count > 0 ? accommodationsToAdd : null);
    }

    private static string BuildAdvisorySystemInstruction() =>
        """
        You are RidePlanner's AI Expedition Advisor helping a rider evaluate feasibility, daily pacing, riding fatigue, buffer days, seasonal conditions, gear, and lodging strategy BEFORE drafting, DURING draft review, OR WHILE editing an existing saved expedition.
        Rules:
        1. Output valid JSON strictly matching the advisory response schema (`reply`, `suggestedAction`, `suggestedActionKind`, and optional `proposedEdits`).
        2. Give concise, practical, realistic road-trip and motorcycle advice (short paragraphs or bullet points inside `reply`).
        3. NEVER invent Google PlaceIds or exact street addresses, and NEVER contradict RidePlanner's authoritative trip/route/budget numbers when provided in context.
        4. When advising on a pre-draft prompt or unapproved draft, leave `proposedEdits` omitted/null, put a crisp 1-sentence instruction in `suggestedAction` when recommending a change, and set `suggestedActionKind` to `Refine` (if a current draft exists) or `Prompt` (if no draft exists yet).
        5. When advising on an ALREADY-SAVED expedition (`Saved expedition currently being viewed/edited in RidePlanner`), set `suggestedAction` to empty and `suggestedActionKind` = `None`. If the rider asks to edit/extend/reorder/update/remove/add items OR you strongly recommend specific concrete changes that they can approve with 1 click, populate `proposedEdits`:
           - For `stopsToAdd`: write specific `searchQuery` strings (place name + city/highway + state/country), do NOT duplicate stops already in the itinerary, and ALWAYS set `insertAfterDisplayOrder` (`0` = before stop #1, `1` = right after stop #1, `N` = after stop #N) so stops insert at the right chronological/route spot instead of at the end!
           - When the rider asks to add places to visit / attractions / flesh out a trip, propose a well-rounded batch of **3–5 concrete stops** (major sights, viewpoints, food/rest halts) in one response rather than just 1 landmark.
           - For moving/reordering existing stops: populate `reorderedStops` using the EXACT `stopId` UUIDs from `[id:...]` in the trip context (`newDisplayOrder` 1..N).
           - For modifying or deleting existing stops: use `stopsToUpdate` / `stopsToRemove` with exact `[id:...]` UUIDs. Leave `newLocationQuery` empty unless changing the physical location.
           - For modifying or deleting existing non-fuel budget estimates: use `budgetEstimatesToUpdate` / `budgetEstimatesToRemove` with exact `[estimateId:...]` UUIDs. NEVER touch or invent Fuel estimates.
           - For deleting existing checklist items: use `checklistItemsToRemove` with exact `[itemId:...]` UUIDs.
           - For proposing a stay: use `accommodationsToAdd` linking to an existing stop without a stay (`tripStopId`) or a newly added stop (`linkedDraftStopKey`), using only `Hotel`, `Hostel`, `Homestay`, `Resort`, `Campsite`, or `Other`.
           - NEVER invent PlaceIds, coordinates, or fake UUIDs.
        """;

    private static string BuildDiscussionPrompt(AiPlanDiscussionRequest request)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var sb = new StringBuilder();
        sb.AppendLine($"Today's date (UTC): {today:dddd, yyyy-MM-dd}");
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
                sb.AppendLine("- Stops in Itinerary (with exact stopId UUIDs for update/remove/reorder):");
                foreach (var stop in saved.Stops.OrderBy(s => s.DisplayOrder))
                {
                    var stayTag = stop.HasAccommodation
                        ? $" [has stay: {stop.AccommodationSummary ?? "Booked"}]"
                        : string.Empty;
                    sb.AppendLine($"  #{stop.DisplayOrder} [id:{stop.Id}] {stop.Name} [{stop.Category}]{stayTag} ({stop.ArrivalDate:yyyy-MM-dd} to {stop.DepartureDate:yyyy-MM-dd}) — {stop.FormattedAddress}");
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
                if (saved.Budget.NonFuelEstimates is { Count: > 0 })
                {
                    sb.AppendLine("- Non-Fuel Budget Estimates (exact estimateId UUIDs for update/remove):");
                    foreach (var est in saved.Budget.NonFuelEstimates.Take(25))
                    {
                        sb.AppendLine($"  [estimateId:{est.Id}] [{est.Category}] {est.Name}: {est.EstimatedAmount:0.##}");
                    }
                }
            }

            sb.AppendLine($"- Gear Checklist: {saved.Checklist.CompletedItems}/{saved.Checklist.TotalItems} completed ({saved.Checklist.RequiredRemainingItems} required item(s) still remaining)");
            if (saved.Checklist.Items is { Count: > 0 })
            {
                sb.AppendLine("- Checklist Items (exact itemId UUIDs for remove):");
                foreach (var item in saved.Checklist.Items.Take(40))
                {
                    var doneTag = item.IsCompleted ? "done" : "pending";
                    var reqTag = item.IsRequired ? "required" : "optional";
                    sb.AppendLine($"  [itemId:{item.Id}] {item.CategoryName}: {item.Title} ({doneTag}, {reqTag})");
                }
            }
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
        string? SuggestedActionKind,
        RawProposedTripEditsEnvelope? ProposedEdits = null);

    private sealed record RawProposedTripEditsEnvelope(
        string? Summary,
        RawTripMetadataEditEnvelope? MetadataUpdate,
        List<RawProposedStopEnvelope>? StopsToAdd,
        List<RawBudgetEstimateEnvelope>? NonFuelEstimatesToAdd,
        List<RawChecklistItemEnvelope>? ChecklistItemsToAdd,
        List<RawProposedStopOrderEnvelope>? ReorderedStops = null,
        List<RawProposedStopUpdateEnvelope>? StopsToUpdate = null,
        List<RawProposedStopRemovalEnvelope>? StopsToRemove = null,
        List<RawProposedBudgetEstimateUpdateEnvelope>? BudgetEstimatesToUpdate = null,
        List<RawProposedBudgetEstimateRemovalEnvelope>? BudgetEstimatesToRemove = null,
        List<RawProposedChecklistItemRemovalEnvelope>? ChecklistItemsToRemove = null,
        List<RawProposedAccommodationAddEnvelope>? AccommodationsToAdd = null);

    private sealed record RawProposedStopUpdateEnvelope(
        string? StopId,
        string? UpdatedName,
        string? UpdatedCategory,
        string? UpdatedArrivalDate,
        string? UpdatedDepartureDate,
        string? UpdatedNotes,
        string? NewLocationQuery,
        string? ApproximateLocation);

    private sealed record RawProposedStopRemovalEnvelope(
        string? StopId,
        string? Name,
        string? Reason);

    private sealed record RawProposedBudgetEstimateUpdateEnvelope(
        string? EstimateId,
        string? UpdatedName,
        decimal? UpdatedAmount);

    private sealed record RawProposedBudgetEstimateRemovalEnvelope(
        string? EstimateId,
        string? Name);

    private sealed record RawProposedChecklistItemRemovalEnvelope(
        string? ItemId,
        string? Title);

    private sealed record RawProposedAccommodationAddEnvelope(
        string? TripStopId,
        string? LinkedDraftStopKey,
        string? Type,
        string? CheckInDate,
        string? CheckOutDate,
        decimal EstimatedCost,
        string? BookingNotes);

    private sealed record RawProposedStopOrderEnvelope(
        string? StopId,
        string? Name,
        int NewDisplayOrder);

    private sealed record RawTripMetadataEditEnvelope(
        string? UpdatedName,
        string? UpdatedDescription,
        string? UpdatedStartDate,
        string? UpdatedEndDate);

    private sealed record RawProposedStopEnvelope(
        string? DraftStopKey,
        int DayNumber,
        string? Name,
        string? SearchQuery,
        string? ApproximateLocation,
        string? Category,
        string? ArrivalDate,
        string? DepartureDate,
        string? Notes,
        int? InsertAfterDisplayOrder = null);

    private sealed record RawBudgetEstimateEnvelope(
        string? Category,
        string? Name,
        decimal EstimatedAmount);

    private sealed record RawChecklistItemEnvelope(
        string? CategoryName,
        string? Title,
        bool IsRequired);

    private sealed record GeminiHttpAttemptResult(
        string RawText,
        string ModelUsed,
        int RetryCount,
        int? InputTokens,
        int? OutputTokens);
}
