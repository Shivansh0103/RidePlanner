using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Exceptions;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.Services;

/// <summary>
/// Validates raw AI expedition proposals, resolves locations authoritatively via
/// IPlaceResolutionService, computes deterministic route/fuel context, and produces
/// a versioned ExpeditionDraftDto.
/// </summary>
public static class CopilotDraftEnricher
{
    private const int DefaultMaxConcurrentPlaceResolutions = 4;

    public static async Task<ExpeditionDraftDto> BuildAndEnrichAsync(
        AiRawExpeditionDraft rawDraft,
        Guid draftId,
        int revision,
        string currencyCode,
        decimal? vehicleMileageKmPerLitre,
        decimal? fuelPricePerLitre,
        IReadOnlyDictionary<string, DraftStopDto>? previousStopsByKey,
        IPlaceResolutionService placeResolutionService,
        IRouteDistanceService routeDistanceService,
        CancellationToken cancellationToken,
        bool shiftPastStartDate = false,
        DateOnly? defaultStartDate = null,
        DateOnly? todayUtc = null)
    {
        var normalizedCurrency = UserProfile.SupportedCurrencies.Contains(currencyCode.Trim().ToUpperInvariant())
            ? currencyCode.Trim().ToUpperInvariant()
            : "INR";

        var errors = ValidateRawDraftBounds(rawDraft);
        if (errors.Count > 0)
        {
            throw new CopilotInvalidOutputException(
                "AI draft failed RidePlanner bounds and relationship validation.",
                new Dictionary<string, string[]> { ["draft"] = errors.ToArray() });
        }

        var warnings = new List<DraftWarningDto>();

        // Deterministic guard against LLMs returning training-cutoff past dates on fresh generations.
        var effectiveToday = todayUtc ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = rawDraft.Metadata.StartDate;
        var endDate = rawDraft.Metadata.EndDate;
        var dateOffsetDays = 0;

        if (shiftPastStartDate && startDate < effectiveToday)
        {
            var durationDays = endDate.DayNumber - startDate.DayNumber;
            var anchorStart = defaultStartDate is { } preferred && preferred >= effectiveToday
                ? preferred
                : effectiveToday.AddDays(14);
            dateOffsetDays = anchorStart.DayNumber - startDate.DayNumber;
            startDate = anchorStart;
            endDate = anchorStart.AddDays(Math.Max(0, durationDays));

            warnings.Add(new DraftWarningDto(
                "DATE_ADJUSTED_TO_FUTURE",
                null,
                $"AI suggested past dates; RidePlanner shifted the expedition to {startDate:yyyy-MM-dd} – {endDate:yyyy-MM-dd}. Adjust dates anytime below."));
        }

        var metadata = new DraftMetadataDto(
            Name: Truncate(rawDraft.Metadata.Name.Trim(), CopilotContractConstraints.MaxTripNameLength),
            Description: string.IsNullOrWhiteSpace(rawDraft.Metadata.Description)
                ? null
                : Truncate(rawDraft.Metadata.Description.Trim(), CopilotContractConstraints.MaxTripDescriptionLength),
            StartDate: startDate,
            EndDate: endDate,
            CurrencyCode: normalizedCurrency,
            TravelStyle: string.IsNullOrWhiteSpace(rawDraft.Metadata.TravelStyle)
                ? null
                : rawDraft.Metadata.TravelStyle.Trim());

        var orderedRawStops = rawDraft.Stops
            .OrderBy(s => s.Sequence)
            .ThenBy(s => s.ArrivalDate)
            .Select(s => dateOffsetDays == 0
                ? s
                : s with
                {
                    ArrivalDate = s.ArrivalDate.AddDays(dateOffsetDays),
                    DepartureDate = s.DepartureDate.AddDays(dateOffsetDays)
                })
            .ToList();

        var resolvedStops = await ResolveStopsAsync(
            orderedRawStops,
            metadata.StartDate,
            metadata.EndDate,
            previousStopsByKey,
            placeResolutionService,
            cancellationToken);

        foreach (var stop in resolvedStops)
        {
            if (stop.ResolutionStatus == PlaceResolutionStatus.Ambiguous)
            {
                warnings.Add(new DraftWarningDto(
                    "PLACE_AMBIGUOUS",
                    stop.DraftStopKey,
                    $"Multiple matches found for '{stop.Name}'. Please confirm the exact location before approving."));
            }
            else if (stop.ResolutionStatus == PlaceResolutionStatus.Unresolved)
            {
                warnings.Add(new DraftWarningDto(
                    "PLACE_UNRESOLVED",
                    stop.DraftStopKey,
                    $"Could not verify '{stop.Name}' with Google Places. Please select a verified location before approving."));
            }
        }

        var accommodations = rawDraft.Accommodations
            .Select(a =>
            {
                var shiftedCheckIn = dateOffsetDays == 0 ? a.CheckInDate : a.CheckInDate.AddDays(dateOffsetDays);
                var shiftedCheckOut = dateOffsetDays == 0 ? a.CheckOutDate : a.CheckOutDate.AddDays(dateOffsetDays);
                return new DraftAccommodationDto(
                    DraftAccommodationKey: a.DraftAccommodationKey.Trim(),
                    LinkedDraftStopKey: a.LinkedDraftStopKey.Trim(),
                    Name: Truncate(a.Name.Trim(), CopilotContractConstraints.MaxStopNameLength),
                    Type: Enum.IsDefined(a.Type) ? a.Type : AccommodationType.Other,
                    CheckInDate: ClampDate(shiftedCheckIn, metadata.StartDate, metadata.EndDate),
                    CheckOutDate: ClampDate(shiftedCheckOut < shiftedCheckIn ? shiftedCheckIn : shiftedCheckOut, metadata.StartDate, metadata.EndDate),
                    EstimatedCost: Math.Max(0m, Math.Round(a.EstimatedCost, 2, MidpointRounding.AwayFromZero)),
                    BookingNotes: string.IsNullOrWhiteSpace(a.BookingNotes)
                        ? null
                        : Truncate(a.BookingNotes.Trim(), CopilotContractConstraints.MaxStopNotesLength));
            })
            .ToList();

        var nonFuelEstimates = (rawDraft.BudgetAllocations?.NonFuelEstimates ?? [])
            .Select(e => new DraftBudgetEstimateDto(
                Category: e.Category,
                Name: Truncate(e.Name.Trim(), CopilotContractConstraints.MaxEstimateNameLength),
                EstimatedAmount: Math.Max(0m, Math.Round(e.EstimatedAmount, 2, MidpointRounding.AwayFromZero))))
            .ToList();

        decimal? targetBudget = rawDraft.BudgetAllocations?.TargetBudget is >= 0m
            ? Math.Round(rawDraft.BudgetAllocations.TargetBudget.Value, 2, MidpointRounding.AwayFromZero)
            : null;

        var budgetAllocations = new DraftBudgetAllocationsDto(targetBudget, nonFuelEstimates);

        var checklist = NormalizeChecklist(rawDraft.Checklist);

        var resolvedCount = resolvedStops.Count(s => s.ResolutionStatus == PlaceResolutionStatus.Resolved);
        var ambiguousCount = resolvedStops.Count(s => s.ResolutionStatus == PlaceResolutionStatus.Ambiguous);
        var unresolvedCount = resolvedStops.Count(s => s.ResolutionStatus == PlaceResolutionStatus.Unresolved);

        var overallStatus = resolvedCount == resolvedStops.Count
            ? OverallResolutionStatus.Resolved
            : resolvedCount > 0
                ? OverallResolutionStatus.Partial
                : OverallResolutionStatus.Unresolved;

        var resolutionSummary = new DraftResolutionSummaryDto(
            overallStatus,
            resolvedCount,
            ambiguousCount,
            unresolvedCount);

        var fuelContext = await BuildFuelContextAsync(
            resolvedStops,
            vehicleMileageKmPerLitre,
            fuelPricePerLitre,
            routeDistanceService,
            warnings,
            cancellationToken);

        return new ExpeditionDraftDto(
            SchemaVersion: CopilotContractConstraints.CurrentSchemaVersion,
            DraftId: draftId,
            Revision: revision,
            Metadata: metadata,
            Stops: resolvedStops,
            Accommodations: accommodations,
            BudgetAllocations: budgetAllocations,
            FuelContext: fuelContext,
            Checklist: checklist,
            ResolutionStatus: resolutionSummary,
            Warnings: warnings);
    }

    private static List<string> ValidateRawDraftBounds(AiRawExpeditionDraft rawDraft)
    {
        var errors = new List<string>();

        if (rawDraft.Metadata is null)
        {
            errors.Add("Draft metadata is required.");
            return errors;
        }

        var trimmedName = rawDraft.Metadata.Name?.Trim() ?? string.Empty;
        if (trimmedName.Length < CopilotContractConstraints.MinTripNameLength)
        {
            errors.Add($"Trip name must be at least {CopilotContractConstraints.MinTripNameLength} characters.");
        }

        if (rawDraft.Metadata.EndDate < rawDraft.Metadata.StartDate)
        {
            errors.Add("EndDate cannot be before StartDate.");
        }
        else if (rawDraft.Metadata.EndDate.DayNumber - rawDraft.Metadata.StartDate.DayNumber > CopilotContractConstraints.MaxTripDurationDays)
        {
            errors.Add($"Expedition duration cannot exceed {CopilotContractConstraints.MaxTripDurationDays} days.");
        }

        if (rawDraft.Stops is null || rawDraft.Stops.Count < CopilotContractConstraints.MinStops)
        {
            errors.Add($"At least {CopilotContractConstraints.MinStops} stop is required.");
            return errors;
        }

        if (rawDraft.Stops.Count > CopilotContractConstraints.MaxStops)
        {
            errors.Add($"Draft cannot exceed {CopilotContractConstraints.MaxStops} stops.");
        }

        var stopKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rawDraft.Stops.Count; i++)
        {
            var stop = rawDraft.Stops[i];
            if (string.IsNullOrWhiteSpace(stop.DraftStopKey))
            {
                errors.Add($"stops[{i}].draftStopKey is required.");
            }
            else if (!stopKeys.Add(stop.DraftStopKey.Trim()))
            {
                errors.Add($"Duplicate draftStopKey '{stop.DraftStopKey}'.");
            }

            if (string.IsNullOrWhiteSpace(stop.Name))
            {
                errors.Add($"stops[{i}].name is required.");
            }

            if (string.IsNullOrWhiteSpace(stop.SearchQuery))
            {
                errors.Add($"stops[{i}].searchQuery is required.");
            }

            if (!Enum.IsDefined(stop.Category))
            {
                errors.Add($"stops[{i}].category is invalid.");
            }

            if (stop.DepartureDate < stop.ArrivalDate)
            {
                errors.Add($"stops[{i}].departureDate cannot be before arrivalDate.");
            }
        }

        foreach (var accommodation in rawDraft.Accommodations ?? [])
        {
            if (string.IsNullOrWhiteSpace(accommodation.LinkedDraftStopKey) ||
                !stopKeys.Contains(accommodation.LinkedDraftStopKey.Trim()))
            {
                errors.Add($"Accommodation '{accommodation.Name}' references unknown stop key '{accommodation.LinkedDraftStopKey}'.");
            }

            if (accommodation.CheckOutDate < accommodation.CheckInDate)
            {
                errors.Add($"Accommodation '{accommodation.Name}' check-out date cannot be before check-in date.");
            }

            if (accommodation.EstimatedCost < 0)
            {
                errors.Add($"Accommodation '{accommodation.Name}' estimated cost cannot be negative.");
            }
        }

        if (rawDraft.BudgetAllocations?.TargetBudget is < 0)
        {
            errors.Add("Target budget cannot be negative.");
        }

        foreach (var estimate in rawDraft.BudgetAllocations?.NonFuelEstimates ?? [])
        {
            if (estimate.Category == BudgetCategoryType.Fuel)
            {
                errors.Add("AI draft nonFuelEstimates must not include Fuel.");
            }
            else if (!Enum.IsDefined(estimate.Category))
            {
                errors.Add($"Invalid budget category '{estimate.Category}'.");
            }

            if (string.IsNullOrWhiteSpace(estimate.Name))
            {
                errors.Add("Budget estimate name is required.");
            }

            if (estimate.EstimatedAmount < 0)
            {
                errors.Add($"Budget estimate '{estimate.Name}' amount cannot be negative.");
            }
        }

        return errors;
    }

    internal static async Task<List<DraftStopDto>> ResolveStopsAsync(
        IReadOnlyList<AiRawStop> orderedStops,
        DateOnly tripStart,
        DateOnly tripEnd,
        IReadOnlyDictionary<string, DraftStopDto>? previousStopsByKey,
        IPlaceResolutionService placeResolutionService,
        CancellationToken cancellationToken)
    {
        using var semaphore = new SemaphoreSlim(DefaultMaxConcurrentPlaceResolutions);

        var tasks = orderedStops.Select(async (rawStop, index) =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var key = rawStop.DraftStopKey.Trim();
                var searchQuery = rawStop.SearchQuery.Trim();
                var arrival = ClampDate(rawStop.ArrivalDate, tripStart, tripEnd);
                var departure = ClampDate(rawStop.DepartureDate < arrival ? arrival : rawStop.DepartureDate, tripStart, tripEnd);

                PlaceResolutionOutcome outcome;
                if (previousStopsByKey is not null &&
                    previousStopsByKey.TryGetValue(key, out var previousStop) &&
                    previousStop.ResolutionStatus == PlaceResolutionStatus.Resolved &&
                    previousStop.ResolvedPlace is not null &&
                    string.Equals(previousStop.SearchQuery.Trim(), searchQuery, StringComparison.OrdinalIgnoreCase))
                {
                    var verified = await placeResolutionService.VerifyPlaceByIdAsync(
                        previousStop.ResolvedPlace.PlaceId,
                        cancellationToken);

                    outcome = verified is not null
                        ? new PlaceResolutionOutcome(PlaceResolutionStatus.Resolved, verified, [], null)
                        : await placeResolutionService.ResolvePlaceAsync(searchQuery, rawStop.ApproximateLocation, cancellationToken);
                }
                else
                {
                    outcome = await placeResolutionService.ResolvePlaceAsync(
                        searchQuery,
                        rawStop.ApproximateLocation,
                        cancellationToken);
                }

                var resolvedPlaceDto = outcome.ResolvedPlace is not null
                    ? ToDto(outcome.ResolvedPlace)
                    : null;

                var candidateDtos = outcome.Candidates
                    .Select(ToDto)
                    .ToList();

                return new DraftStopDto(
                    DraftStopKey: key,
                    Sequence: index + 1,
                    DayNumber: Math.Max(1, rawStop.DayNumber),
                    Name: Truncate(rawStop.Name.Trim(), CopilotContractConstraints.MaxStopNameLength),
                    SearchQuery: searchQuery,
                    ApproximateLocation: string.IsNullOrWhiteSpace(rawStop.ApproximateLocation)
                        ? null
                        : rawStop.ApproximateLocation.Trim(),
                    Category: rawStop.Category,
                    ArrivalDate: arrival,
                    DepartureDate: departure,
                    Notes: string.IsNullOrWhiteSpace(rawStop.Notes)
                        ? null
                        : Truncate(rawStop.Notes.Trim(), CopilotContractConstraints.MaxStopNotesLength),
                    ResolutionStatus: outcome.Status,
                    ResolvedPlace: resolvedPlaceDto,
                    CandidatePlaces: candidateDtos);
            }
            finally
            {
                semaphore.Release();
            }
        });

        var resolved = await Task.WhenAll(tasks);
        return resolved.ToList();
    }

    private static async Task<DraftFuelContextDto> BuildFuelContextAsync(
        IReadOnlyList<DraftStopDto> stops,
        decimal? vehicleMileageKmPerLitre,
        decimal? fuelPricePerLitre,
        IRouteDistanceService routeDistanceService,
        List<DraftWarningDto> warnings,
        CancellationToken cancellationToken)
    {
        if (stops.Count < 2)
        {
            var reason = "At least two verified stops are required to compute authoritative route distance.";
            warnings.Add(new DraftWarningDto("FUEL_PENDING", null, reason));
            return FuelContextCalculator.Build(null, vehicleMileageKmPerLitre, fuelPricePerLitre, reason);
        }

        if (stops.Any(s => s.ResolutionStatus != PlaceResolutionStatus.Resolved || s.ResolvedPlace is null))
        {
            var reason = "Fuel remains pending until all ambiguous or unresolved stops are confirmed.";
            warnings.Add(new DraftWarningDto("FUEL_PENDING", null, reason));
            return FuelContextCalculator.Build(null, vehicleMileageKmPerLitre, fuelPricePerLitre, reason);
        }

        var waypoints = stops
            .Select(s => new VerifiedWaypoint(
                s.ResolvedPlace!.PlaceId,
                s.ResolvedPlace.Latitude,
                s.ResolvedPlace.Longitude))
            .ToList();

        var routeResult = await routeDistanceService.ComputeDrivingDistanceKmAsync(waypoints, cancellationToken);
        if (!routeResult.IsAvailable || !routeResult.DistanceKm.HasValue || routeResult.DistanceKm.Value <= 0)
        {
            var reason = routeResult.UnavailableReason ?? "Authoritative route distance is currently unavailable; fuel remains pending.";
            warnings.Add(new DraftWarningDto("FUEL_PENDING", null, reason));
            return FuelContextCalculator.Build(null, vehicleMileageKmPerLitre, fuelPricePerLitre, reason);
        }

        return FuelContextCalculator.Build(
            routeResult.DistanceKm.Value,
            vehicleMileageKmPerLitre,
            fuelPricePerLitre);
    }

    private static DraftChecklistDto NormalizeChecklist(AiRawChecklist? checklist)
    {
        if (checklist?.Categories is null || checklist.Categories.Count == 0)
        {
            return new DraftChecklistDto([]);
        }

        var categories = new List<DraftChecklistCategoryDto>();
        foreach (var category in checklist.Categories.Take(CopilotContractConstraints.MaxChecklistCategories))
        {
            if (string.IsNullOrWhiteSpace(category.Name))
            {
                continue;
            }

            var items = (category.Items ?? [])
                .Where(item => !string.IsNullOrWhiteSpace(item.Title))
                .Take(CopilotContractConstraints.MaxChecklistItemsPerCategory)
                .Select(item => new DraftChecklistItemDto(
                    Truncate(item.Title.Trim(), CopilotContractConstraints.MaxChecklistItemTitleLength),
                    item.IsRequired))
                .ToList();

            if (items.Count > 0)
            {
                categories.Add(new DraftChecklistCategoryDto(
                    Truncate(category.Name.Trim(), CopilotContractConstraints.MaxChecklistCategoryNameLength),
                    items));
            }
        }

        return new DraftChecklistDto(categories);
    }

    private static VerifiedPlaceDto ToDto(VerifiedPlaceResult result) =>
        new(
            result.PlaceId,
            result.DisplayName,
            result.FormattedAddress,
            result.Latitude,
            result.Longitude);

    private static DateOnly ClampDate(DateOnly date, DateOnly min, DateOnly max)
    {
        if (date < min) return min;
        if (date > max) return max;
        return date;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength].TrimEnd();
}
