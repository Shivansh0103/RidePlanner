using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.DiscussExpeditionPlan;

public sealed class DiscussExpeditionPlanCommandHandler
    : IRequestHandler<DiscussExpeditionPlanCommand, DiscussExpeditionResponse>
{
    private readonly IExpeditionPlanAdvisor _planAdvisor;
    private readonly IUserProfileRepository _userProfileRepository;
    private readonly ICurrentUserService _currentUserService;

    public DiscussExpeditionPlanCommandHandler(
        IExpeditionPlanAdvisor planAdvisor,
        IUserProfileRepository userProfileRepository,
        ICurrentUserService currentUserService)
    {
        _planAdvisor = planAdvisor;
        _userProfileRepository = userProfileRepository;
        _currentUserService = currentUserService;
    }

    public async Task<DiscussExpeditionResponse> Handle(
        DiscussExpeditionPlanCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var profile = await _userProfileRepository.GetByUserIdAsync(currentUserId, cancellationToken);
        var currencyCode = profile?.PreferredCurrencyCode ?? "INR";
        var distanceUnit = profile?.DistanceUnit ?? DistanceUnit.Kilometers;

        var normalizedHistory = (request.History ?? [])
            .Select(t => new AiChatTurn(
                string.Equals(t.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                t.Content.Trim()))
            .ToList();

        var result = await _planAdvisor.DiscussAsync(
            new AiPlanDiscussionRequest(
                Message: request.Message.Trim(),
                History: normalizedHistory,
                CurrentDraft: request.CurrentDraft,
                CurrentPrompt: string.IsNullOrWhiteSpace(request.CurrentPrompt) ? null : request.CurrentPrompt.Trim(),
                PreferredCurrencyCode: currencyCode,
                PreferredDistanceUnit: distanceUnit,
                DefaultVehicleName: profile?.DefaultVehicleName,
                DefaultFuelEfficiencyKmPerLitre: profile?.DefaultFuelEfficiencyKmPerLitre),
            cancellationToken);

        return new DiscussExpeditionResponse(
            result.Reply,
            result.SuggestedAction,
            result.SuggestedActionKind);
    }
}
