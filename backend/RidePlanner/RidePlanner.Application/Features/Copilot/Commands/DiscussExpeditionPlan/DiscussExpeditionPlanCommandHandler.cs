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
    private readonly ITripRepository _tripRepository;
    private readonly ITripStopRepository _tripStopRepository;
    private readonly IAccommodationRepository _accommodationRepository;
    private readonly IChecklistRepository _checklistRepository;

    public DiscussExpeditionPlanCommandHandler(
        IExpeditionPlanAdvisor planAdvisor,
        IUserProfileRepository userProfileRepository,
        ICurrentUserService currentUserService,
        ITripRepository tripRepository,
        ITripStopRepository tripStopRepository,
        IAccommodationRepository accommodationRepository,
        IChecklistRepository checklistRepository)
    {
        _planAdvisor = planAdvisor;
        _userProfileRepository = userProfileRepository;
        _currentUserService = currentUserService;
        _tripRepository = tripRepository;
        _tripStopRepository = tripStopRepository;
        _accommodationRepository = accommodationRepository;
        _checklistRepository = checklistRepository;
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

        AiPersistedTripContext? persistedTrip = null;
        if (request.TripId.HasValue && request.TripId.Value != Guid.Empty)
        {
            persistedTrip = await LoadPersistedTripContextAsync(
                request.TripId.Value,
                currentUserId,
                cancellationToken);
        }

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
                DefaultFuelEfficiencyKmPerLitre: profile?.DefaultFuelEfficiencyKmPerLitre,
                PersistedTrip: persistedTrip),
            cancellationToken);

        return new DiscussExpeditionResponse(
            result.Reply,
            result.SuggestedAction,
            result.SuggestedActionKind);
    }

    private async Task<AiPersistedTripContext> LoadPersistedTripContextAsync(
        Guid tripId,
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        var trip = await _tripRepository.GetWithBudgetAsync(tripId, ownerUserId, cancellationToken)
            ?? throw new NotFoundException("Trip", tripId);

        var stops = await _tripStopRepository.GetByTripIdAsync(tripId, cancellationToken);
        var accommodations = await _accommodationRepository.GetByTripIdAsync(tripId, cancellationToken);
        var categories = await _checklistRepository.GetCategoriesByTripIdAsync(tripId, cancellationToken);

        var stopContexts = stops
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new AiPersistedTripStopContext(
                s.DisplayOrder,
                s.Name,
                s.Category,
                s.ArrivalDate,
                s.DepartureDate,
                s.FormattedAddress))
            .ToList();

        var stopNamesById = stops.ToDictionary(s => s.Id, s => s.Name);
        var accommodationNames = accommodations
            .Select(a =>
            {
                var placeName = a.TripStop?.Name
                    ?? (stopNamesById.TryGetValue(a.TripStopId, out var name) ? name : "Stop");
                return $"{placeName} ({a.Type})";
            })
            .ToList();

        var budgetContext = trip.Budget is null
            ? null
            : new AiPersistedTripBudgetContext(
                trip.Budget.TargetBudget,
                trip.Budget.EstimatedCost,
                trip.Budget.ActualCost);

        var allItems = categories.SelectMany(c => c.Items).ToList();
        var checklistContext = new AiPersistedTripChecklistContext(
            TotalItems: allItems.Count,
            CompletedItems: allItems.Count(i => i.IsCompleted),
            RequiredRemainingItems: allItems.Count(i => i.IsRequired && !i.IsCompleted));

        return new AiPersistedTripContext(
            trip.Id,
            trip.Name,
            trip.Status,
            trip.StartDate,
            trip.EndDate,
            trip.Description,
            stopContexts,
            accommodationNames,
            budgetContext,
            checklistContext);
    }
}
