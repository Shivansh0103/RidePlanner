using MediatR;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Abstractions.Identity;
using RidePlanner.Application.Abstractions.Persistence;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Enums;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Application.Features.Copilot.Commands.RefineExpeditionDraft;

public sealed class RefineExpeditionDraftCommandHandler
    : IRequestHandler<RefineExpeditionDraftCommand, ExpeditionDraftDto>
{
    private readonly IExpeditionDraftGenerator _draftGenerator;
    private readonly IPlaceResolutionService _placeResolutionService;
    private readonly IRouteDistanceService _routeDistanceService;
    private readonly IUserProfileRepository _userProfileRepository;
    private readonly ICurrentUserService _currentUserService;

    public RefineExpeditionDraftCommandHandler(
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
        RefineExpeditionDraftCommand request,
        CancellationToken cancellationToken = default)
    {
        var currentUserId = _currentUserService.UserId
            ?? throw new UnauthorizedException("User is not authenticated.");

        var profile = await _userProfileRepository.GetByUserIdAsync(currentUserId, cancellationToken);
        var currencyCode = string.IsNullOrWhiteSpace(request.CurrentDraft.Metadata.CurrencyCode)
            ? (profile?.PreferredCurrencyCode ?? "INR")
            : request.CurrentDraft.Metadata.CurrencyCode;
        var distanceUnit = profile?.DistanceUnit ?? DistanceUnit.Kilometers;
        var vehicleMileage = request.CurrentDraft.FuelContext?.VehicleMileageKmPerLitre
            ?? profile?.DefaultFuelEfficiencyKmPerLitre;
        var fuelPrice = request.CurrentDraft.FuelContext?.FuelPricePerLitre;

        // Strip authoritative PlaceIds, coordinates, and fuel estimates before sending to AI.
        var sanitizedRawDraft = MapToRawIntent(request.CurrentDraft);

        var aiResult = await _draftGenerator.RefineAsync(
            new AiDraftRefinementRequest(
                CurrentDraft: sanitizedRawDraft,
                Instruction: request.Instruction.Trim(),
                PreferredCurrencyCode: currencyCode,
                PreferredDistanceUnit: distanceUnit,
                DefaultVehicleName: profile?.DefaultVehicleName,
                DefaultFuelEfficiencyKmPerLitre: vehicleMileage),
            cancellationToken);

        var previousStopsByKey = request.CurrentDraft.Stops
            .GroupBy(s => s.DraftStopKey.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        return await CopilotDraftEnricher.BuildAndEnrichAsync(
            rawDraft: aiResult.Draft,
            draftId: request.CurrentDraft.DraftId,
            revision: request.CurrentDraft.Revision + 1,
            currencyCode: currencyCode,
            vehicleMileageKmPerLitre: vehicleMileage,
            fuelPricePerLitre: fuelPrice,
            previousStopsByKey: previousStopsByKey,
            placeResolutionService: _placeResolutionService,
            routeDistanceService: _routeDistanceService,
            cancellationToken: cancellationToken);
    }

    private static AiRawExpeditionDraft MapToRawIntent(ExpeditionDraftDto draft)
    {
        var metadata = new AiRawMetadata(
            draft.Metadata.Name,
            draft.Metadata.Description,
            draft.Metadata.StartDate,
            draft.Metadata.EndDate,
            draft.Metadata.TravelStyle);

        var stops = draft.Stops
            .Select(s => new AiRawStop(
                s.DraftStopKey,
                s.Sequence,
                s.DayNumber,
                s.Name,
                s.SearchQuery,
                s.ApproximateLocation,
                s.Category,
                s.ArrivalDate,
                s.DepartureDate,
                s.Notes))
            .ToList();

        var accommodations = (draft.Accommodations ?? [])
            .Select(a => new AiRawAccommodation(
                a.DraftAccommodationKey,
                a.LinkedDraftStopKey,
                a.Name,
                a.Type,
                a.CheckInDate,
                a.CheckOutDate,
                a.EstimatedCost,
                a.BookingNotes))
            .ToList();

        var estimates = (draft.BudgetAllocations?.NonFuelEstimates ?? [])
            .Where(e => e.Category != BudgetCategoryType.Fuel)
            .Select(e => new AiRawBudgetEstimate(e.Category, e.Name, e.EstimatedAmount))
            .ToList();

        var budget = new AiRawBudgetAllocations(
            draft.BudgetAllocations?.TargetBudget,
            estimates);

        var checklistCategories = (draft.Checklist?.Categories ?? [])
            .Select(c => new AiRawChecklistCategory(
                c.Name,
                c.Items.Select(i => new AiRawChecklistItem(i.Title, i.IsRequired)).ToList()))
            .ToList();

        return new AiRawExpeditionDraft(
            metadata,
            stops,
            accommodations,
            budget,
            new AiRawChecklist(checklistCategories));
    }
}
