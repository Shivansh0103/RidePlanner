using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.GenerateExpeditionDraft;

public sealed class GenerateExpeditionDraftCommandHandler
    : IRequestHandler<GenerateExpeditionDraftCommand, ExpeditionDraftDto>
{
    private readonly IExpeditionDraftGenerator _draftGenerator;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly IRouteDistanceService _routeDistanceService;
    private readonly IUserProfileRepository _userProfileRepository;
    private readonly ICurrentUserService _currentUserService;

    public GenerateExpeditionDraftCommandHandler(
        IExpeditionDraftGenerator draftGenerator,
        IPlaceResolutionService placeResolutionService,
        IRouteDistanceService routeDistanceService,
        IUserProfileRepository userProfileRepository,
        ICurrentUserService currentUserService)
    {
        _draftGenerator = draftGenerator;
        _placeResolutionService = placeResolutionService;
        _routeDistanceService = routeDistanceService;
        _userProfileRepository = userProfileRepository;
        _currentUserService = currentUserService;
    }

    public async Task<ExpeditionDraftDto> Handle(
        GenerateExpeditionDraftCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var profile = await _userProfileRepository.GetByUserIdAsync(currentUserId, cancellationToken);
        var currencyCode = profile?.PreferredCurrencyCode ?? "INR";
        var distanceUnit = profile?.DistanceUnit ?? DistanceUnit.Kilometers;
        var vehicleMileage = request.VehicleMileageKmPerLitre ?? profile?.DefaultFuelEfficiencyKmPerLitre;

        var aiResult = await _draftGenerator.GenerateAsync(
            new AiDraftGenerationRequest(
                Prompt: request.Prompt.Trim(),
                PreferredStartDate: request.PreferredStartDate,
                TargetBudget: request.TargetBudget,
                PreferredCurrencyCode: currencyCode,
                PreferredDistanceUnit: distanceUnit,
                DefaultVehicleName: profile?.DefaultVehicleName,
                DefaultFuelEfficiencyKmPerLitre: vehicleMileage),
            cancellationToken);

        return await CopilotDraftEnricher.BuildAndEnrichAsync(
            rawDraft: aiResult.Draft,
            draftId: Guid.NewGuid(),
            revision: 1,
            currencyCode: currencyCode,
            vehicleMileageKmPerLitre: vehicleMileage,
            fuelPricePerLitre: request.FuelPricePerLitre,
            previousStopsByKey: null,
            placeResolutionService: _placeResolutionService,
            routeDistanceService: _routeDistanceService,
            cancellationToken: cancellationToken,
            shiftPastStartDate: true,
            defaultStartDate: request.PreferredStartDate);
    }
}
