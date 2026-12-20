using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Abstractions.Copilot;

/// <summary>
/// Provider-agnostic advisory chat service that answers rider questions about
/// feasibility, pacing, route stops, or logistics before or during draft review
/// without writing unapproved trips or overriding RidePlanner route/fuel truth.
/// </summary>
public interface IExpeditionPlanAdvisor
{
    Task<AiPlanDiscussionResult> DiscussAsync(
        AiPlanDiscussionRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record AiChatTurn(
    string Role,
    string Content);

public sealed record AiPlanDiscussionRequest(
    string Message,
    IReadOnlyList<AiChatTurn> History,
    ExpeditionDraftDto? CurrentDraft,
    string? CurrentPrompt,
    string PreferredCurrencyCode,
    DistanceUnit PreferredDistanceUnit,
    string? DefaultVehicleName,
    decimal? DefaultFuelEfficiencyKmPerLitre);

public sealed record AiPlanDiscussionResult(
    string Reply,
    string? SuggestedAction,
    string? SuggestedActionKind,
    string ProviderName,
    string ModelName,
    int RetryCount,
    int? InputTokens,
    int? OutputTokens);
