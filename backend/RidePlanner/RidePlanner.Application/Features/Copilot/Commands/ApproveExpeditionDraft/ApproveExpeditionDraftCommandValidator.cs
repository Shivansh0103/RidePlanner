using FluentValidation;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Entities;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.Commands.ApproveExpeditionDraft;

public sealed class ApproveExpeditionDraftCommandValidator : AbstractValidator<ApproveExpeditionDraftCommand>
{
    public ApproveExpeditionDraftCommandValidator()
    {
        RuleFor(x => x.ApprovalRequestId)
            .NotEmpty().WithMessage("Approval request ID is required for idempotency.");

        RuleFor(x => x.Draft)
            .NotNull().WithMessage("Expedition draft payload is required.");

        When(x => x.Draft is not null, () =>
        {
            RuleFor(x => x.Draft.SchemaVersion)
                .Equal(CopilotContractConstraints.CurrentSchemaVersion)
                .WithMessage($"Unsupported draft schema version. Expected '{CopilotContractConstraints.CurrentSchemaVersion}'.");

            RuleFor(x => x.Draft.DraftId)
                .NotEmpty().WithMessage("Draft ID is required.");

            RuleFor(x => x.Draft.Revision)
                .GreaterThanOrEqualTo(1).WithMessage("Draft revision must be at least 1.");

            RuleFor(x => x.Draft.Metadata)
                .NotNull().WithMessage("Draft metadata is required.");

            When(x => x.Draft.Metadata is not null, () =>
            {
                RuleFor(x => x.Draft.Metadata.Name)
                    .NotEmpty().WithMessage("Trip name cannot be empty.")
                    .Must(n => n != null && n.Trim().Length >= CopilotContractConstraints.MinTripNameLength)
                    .WithMessage($"Trip name must be at least {CopilotContractConstraints.MinTripNameLength} characters.")
                    .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxTripNameLength)
                    .WithMessage($"Trip name cannot exceed {CopilotContractConstraints.MaxTripNameLength} characters.");

                RuleFor(x => x.Draft.Metadata.Description)
                    .Must(d => d == null || d.Trim().Length <= CopilotContractConstraints.MaxTripDescriptionLength)
                    .WithMessage($"Description cannot exceed {CopilotContractConstraints.MaxTripDescriptionLength} characters.");

                RuleFor(x => x.Draft.Metadata.EndDate)
                    .GreaterThanOrEqualTo(x => x.Draft.Metadata.StartDate)
                    .WithMessage("End date cannot be before start date.");

                RuleFor(x => x.Draft.Metadata)
                    .Must(m => m.EndDate.DayNumber - m.StartDate.DayNumber <= CopilotContractConstraints.MaxTripDurationDays)
                    .WithMessage($"Expedition duration cannot exceed {CopilotContractConstraints.MaxTripDurationDays} days.");

                RuleFor(x => x.Draft.Metadata.CurrencyCode)
                    .NotEmpty()
                    .Must(c => c != null && UserProfile.SupportedCurrencies.Contains(c.Trim().ToUpperInvariant()))
                    .WithMessage($"Currency must be one of: {string.Join(", ", UserProfile.SupportedCurrencies)}.");
            });

            RuleFor(x => x.Draft.Stops)
                .NotEmpty().WithMessage("At least one stop is required.")
                .Must(s => s == null || s.Count <= CopilotContractConstraints.MaxStops)
                .WithMessage($"Draft cannot exceed {CopilotContractConstraints.MaxStops} stops.")
                .Must(HaveUniqueStopKeys).WithMessage("Stop keys must be unique.");

            RuleForEach(x => x.Draft.Stops).ChildRules(stop =>
            {
                stop.RuleFor(s => s.DraftStopKey)
                    .NotEmpty().WithMessage("Stop key is required.");

                stop.RuleFor(s => s.Name)
                    .NotEmpty().WithMessage("Stop name cannot be empty.")
                    .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxStopNameLength)
                    .WithMessage($"Stop name cannot exceed {CopilotContractConstraints.MaxStopNameLength} characters.");

                stop.RuleFor(s => s.Notes)
                    .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxStopNotesLength)
                    .WithMessage($"Stop notes cannot exceed {CopilotContractConstraints.MaxStopNotesLength} characters.");

                stop.RuleFor(s => s.Category)
                    .Must(c => Enum.IsDefined(c))
                    .WithMessage("Invalid stop category.");

                stop.RuleFor(s => s.DepartureDate)
                    .GreaterThanOrEqualTo(s => s.ArrivalDate)
                    .WithMessage("Stop departure date cannot be before arrival date.");
            });

            When(x => x.Draft.Metadata is not null && x.Draft.Stops is not null, () =>
            {
                RuleFor(x => x.Draft)
                    .Must(d => d.Stops.All(s => s.ArrivalDate >= d.Metadata.StartDate && s.DepartureDate <= d.Metadata.EndDate))
                    .WithMessage("All stop dates must fall within the trip start and end dates.");
            });

            When(x => x.Draft.Accommodations is not null, () =>
            {
                RuleFor(x => x.Draft)
                    .Must(d => HaveValidUniqueAccommodationStopLinks(d))
                    .WithMessage("Each accommodation must reference an existing unique stop key.");

                RuleForEach(x => x.Draft.Accommodations).ChildRules(acc =>
                {
                    acc.RuleFor(a => a.Name)
                        .NotEmpty().WithMessage("Accommodation name is required.")
                        .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxStopNameLength);

                    acc.RuleFor(a => a.Type)
                        .Must(t => Enum.IsDefined(t))
                        .WithMessage("Invalid accommodation type.");

                    acc.RuleFor(a => a.CheckOutDate)
                        .GreaterThanOrEqualTo(a => a.CheckInDate)
                        .WithMessage("Accommodation check-out date cannot be before check-in date.");

                    acc.RuleFor(a => a.EstimatedCost)
                        .GreaterThanOrEqualTo(0m)
                        .WithMessage("Accommodation cost cannot be negative.");
                });
            });

            When(x => x.Draft.BudgetAllocations is not null, () =>
            {
                RuleFor(x => x.Draft.BudgetAllocations.TargetBudget)
                    .GreaterThanOrEqualTo(0m)
                    .When(x => x.Draft.BudgetAllocations.TargetBudget.HasValue)
                    .WithMessage("Target budget cannot be negative.");

                RuleForEach(x => x.Draft.BudgetAllocations.NonFuelEstimates).ChildRules(est =>
                {
                    est.RuleFor(e => e.Category)
                        .Must(c => Enum.IsDefined(c) && c != BudgetCategoryType.Fuel)
                        .WithMessage("Non-fuel estimates cannot use Fuel category.");

                    est.RuleFor(e => e.Name)
                        .NotEmpty().WithMessage("Budget estimate name is required.")
                        .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxEstimateNameLength);

                    est.RuleFor(e => e.EstimatedAmount)
                        .GreaterThanOrEqualTo(0m)
                        .WithMessage("Budget estimate amount cannot be negative.");
                }).When(x => x.Draft.BudgetAllocations.NonFuelEstimates is not null);
            });

            When(x => x.Draft.FuelContext is not null, () =>
            {
                RuleFor(x => x.Draft.FuelContext.VehicleMileageKmPerLitre)
                    .GreaterThan(0m)
                    .LessThanOrEqualTo(200m)
                    .When(x => x.Draft.FuelContext.VehicleMileageKmPerLitre.HasValue)
                    .WithMessage("Vehicle mileage must be positive and not exceed 200 km/L.");

                RuleFor(x => x.Draft.FuelContext.FuelPricePerLitre)
                    .GreaterThan(0m)
                    .When(x => x.Draft.FuelContext.FuelPricePerLitre.HasValue)
                    .WithMessage("Fuel price must be greater than zero.");
            });

            When(x => x.Draft.Checklist?.Categories is not null, () =>
            {
                RuleFor(x => x.Draft.Checklist.Categories)
                    .Must(c => c.Count <= CopilotContractConstraints.MaxChecklistCategories)
                    .WithMessage($"Checklist cannot exceed {CopilotContractConstraints.MaxChecklistCategories} categories.");

                RuleForEach(x => x.Draft.Checklist.Categories).ChildRules(cat =>
                {
                    cat.RuleFor(c => c.Name)
                        .NotEmpty()
                        .Must(n => n == null || n.Trim().Length <= CopilotContractConstraints.MaxChecklistCategoryNameLength);

                    cat.RuleFor(c => c.Items)
                        .Must(i => i == null || i.Count <= CopilotContractConstraints.MaxChecklistItemsPerCategory);

                    cat.RuleForEach(c => c.Items).ChildRules(item =>
                    {
                        item.RuleFor(i => i.Title)
                            .NotEmpty()
                            .Must(t => t == null || t.Trim().Length <= CopilotContractConstraints.MaxChecklistItemTitleLength);
                    }).When(c => c.Items is not null);
                });
            });
        });
    }

    private static bool HaveUniqueStopKeys(IReadOnlyList<DTOs.DraftStopDto>? stops)
    {
        if (stops is null) return false;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return stops.All(s => !string.IsNullOrWhiteSpace(s.DraftStopKey) && seen.Add(s.DraftStopKey.Trim()));
    }

    private static bool HaveValidUniqueAccommodationStopLinks(DTOs.ExpeditionDraftDto draft)
    {
        if (draft.Stops is null || draft.Accommodations is null) return true;

        var stopKeys = draft.Stops
            .Select(s => s.DraftStopKey.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var linkedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var acc in draft.Accommodations)
        {
            var key = acc.LinkedDraftStopKey?.Trim() ?? string.Empty;
            if (!stopKeys.Contains(key) || !linkedKeys.Add(key))
            {
                return false;
            }
        }

        return true;
    }
}
