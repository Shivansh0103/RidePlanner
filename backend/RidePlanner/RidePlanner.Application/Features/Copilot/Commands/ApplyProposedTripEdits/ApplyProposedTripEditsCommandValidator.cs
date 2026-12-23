using FluentValidation;
using RidePlanner.Application.Abstractions.Copilot;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;

public sealed class ApplyProposedTripEditsCommandValidator : AbstractValidator<ApplyProposedTripEditsCommand>
{
    public ApplyProposedTripEditsCommandValidator()
    {
        RuleFor(x => x.TripId).NotEmpty();
        RuleFor(x => x.ProposedEdits).NotNull();

        When(x => x.ProposedEdits is not null, () =>
        {
            RuleFor(x => x.ProposedEdits.TripId)
                .Equal(x => x.TripId)
                .WithMessage("Proposed edits TripId must match the target trip route parameter.");

            RuleFor(x => x)
                .Must(HasAtLeastOneChange)
                .WithMessage("At least one metadata change, stop, budget estimate, or checklist item is required.");

            When(x => x.ProposedEdits.MetadataUpdate is not null, () =>
            {
                RuleFor(x => x.ProposedEdits.MetadataUpdate!.UpdatedName)
                    .MinimumLength(CopilotContractConstraints.MinTripNameLength)
                    .MaximumLength(CopilotContractConstraints.MaxTripNameLength)
                    .When(x => !string.IsNullOrWhiteSpace(x.ProposedEdits.MetadataUpdate!.UpdatedName));

                RuleFor(x => x.ProposedEdits.MetadataUpdate!.UpdatedDescription)
                    .MaximumLength(CopilotContractConstraints.MaxTripDescriptionLength)
                    .When(x => x.ProposedEdits.MetadataUpdate!.UpdatedDescription is not null);
            });

            When(x => x.ProposedEdits.StopsToAdd is not null, () =>
            {
                RuleFor(x => x.ProposedEdits.StopsToAdd!.Count)
                    .LessThanOrEqualTo(10)
                    .WithMessage("Cannot apply more than 10 new stops in a single approval.");

                RuleForEach(x => x.ProposedEdits.StopsToAdd!).ChildRules(stop =>
                {
                    stop.RuleFor(s => s.Name)
                        .NotEmpty()
                        .MaximumLength(CopilotContractConstraints.MaxStopNameLength);

                    stop.RuleFor(s => s.Category).IsInEnum();

                    stop.RuleFor(s => s.DepartureDate)
                        .GreaterThanOrEqualTo(s => s.ArrivalDate)
                        .WithMessage("Stop departureDate cannot be before arrivalDate.");

                    stop.RuleFor(s => s.ResolutionStatus)
                        .Equal(PlaceResolutionStatus.Resolved)
                        .WithMessage("Every proposed stop must be resolved to a Google Place before applying.");

                    stop.RuleFor(s => s.ResolvedPlace)
                        .NotNull()
                        .WithMessage("ResolvedPlace is required for every proposed stop.");

                    stop.RuleFor(s => s.ResolvedPlace!.PlaceId)
                        .NotEmpty()
                        .MaximumLength(CopilotContractConstraints.MaxPlaceIdLength)
                        .When(s => s.ResolvedPlace is not null);

                    stop.RuleFor(s => s.InsertAfterDisplayOrder)
                        .GreaterThanOrEqualTo(0)
                        .When(s => s.InsertAfterDisplayOrder.HasValue);
                });
            });

            When(x => x.ProposedEdits.ReorderedStops is not null, () =>
            {
                RuleFor(x => x.ProposedEdits.ReorderedStops!.Count)
                    .LessThanOrEqualTo(CopilotContractConstraints.MaxStops);

                RuleForEach(x => x.ProposedEdits.ReorderedStops!).ChildRules(item =>
                {
                    item.RuleFor(r => r.StopId).NotEmpty();
                    item.RuleFor(r => r.NewDisplayOrder).GreaterThan(0);
                });
            });

            When(x => x.ProposedEdits.NonFuelEstimatesToAdd is not null, () =>
            {
                RuleFor(x => x.ProposedEdits.NonFuelEstimatesToAdd!.Count)
                    .LessThanOrEqualTo(10);

                RuleForEach(x => x.ProposedEdits.NonFuelEstimatesToAdd!).ChildRules(est =>
                {
                    est.RuleFor(e => e.Category)
                        .Must(c => Enum.IsDefined(c) && c != BudgetCategoryType.Fuel)
                        .WithMessage("Fuel estimates are owned by RidePlanner's Fuel Calculator and cannot be added via Copilot edits.");
                    est.RuleFor(e => e.Name)
                        .NotEmpty()
                        .MaximumLength(CopilotContractConstraints.MaxEstimateNameLength);
                    est.RuleFor(e => e.EstimatedAmount).GreaterThanOrEqualTo(0m);
                });
            });

            When(x => x.ProposedEdits.ChecklistItemsToAdd is not null, () =>
            {
                RuleFor(x => x.ProposedEdits.ChecklistItemsToAdd!.Count)
                    .LessThanOrEqualTo(20);

                RuleForEach(x => x.ProposedEdits.ChecklistItemsToAdd!).ChildRules(item =>
                {
                    item.RuleFor(i => i.CategoryName)
                        .NotEmpty()
                        .MaximumLength(CopilotContractConstraints.MaxChecklistCategoryNameLength);
                    item.RuleFor(i => i.Title)
                        .NotEmpty()
                        .MaximumLength(CopilotContractConstraints.MaxChecklistItemTitleLength);
                });
            });
        });
    }

    private static bool HasAtLeastOneChange(ApplyProposedTripEditsCommand command)
    {
        var edits = command.ProposedEdits;
        var hasMeta = edits.MetadataUpdate is not null &&
                      (!string.IsNullOrWhiteSpace(edits.MetadataUpdate.UpdatedName) ||
                       edits.MetadataUpdate.UpdatedDescription is not null ||
                       edits.MetadataUpdate.UpdatedStartDate.HasValue ||
                       edits.MetadataUpdate.UpdatedEndDate.HasValue);

        return hasMeta
            || (edits.StopsToAdd?.Count ?? 0) > 0
            || (edits.NonFuelEstimatesToAdd?.Count ?? 0) > 0
            || (edits.ChecklistItemsToAdd?.Count ?? 0) > 0
            || (edits.ReorderedStops?.Count ?? 0) > 0;
    }
}
