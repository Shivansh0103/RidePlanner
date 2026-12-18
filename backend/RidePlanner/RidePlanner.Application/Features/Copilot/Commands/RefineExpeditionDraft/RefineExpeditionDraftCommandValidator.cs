using FluentValidation;
using RidePlanner.Application.Features.Copilot.Services;
using RidePlanner.Domain.Enums;

namespace RidePlanner.Application.Features.Copilot.Commands.RefineExpeditionDraft;

public sealed class RefineExpeditionDraftCommandValidator : AbstractValidator<RefineExpeditionDraftCommand>
{
    public RefineExpeditionDraftCommandValidator()
    {
        RuleFor(x => x.Instruction)
            .NotEmpty().WithMessage("Refinement instruction is required.")
            .Must(i => !string.IsNullOrWhiteSpace(i) && i.Trim().Length >= CopilotContractConstraints.MinInstructionLength)
            .WithMessage($"Instruction must be at least {CopilotContractConstraints.MinInstructionLength} characters.")
            .Must(i => i == null || i.Trim().Length <= CopilotContractConstraints.MaxInstructionLength)
            .WithMessage($"Instruction cannot exceed {CopilotContractConstraints.MaxInstructionLength} characters.");

        RuleFor(x => x.CurrentDraft)
            .NotNull().WithMessage("Current draft is required.");

        When(x => x.CurrentDraft is not null, () =>
        {
            RuleFor(x => x.CurrentDraft.SchemaVersion)
                .Equal(CopilotContractConstraints.CurrentSchemaVersion)
                .WithMessage($"Unsupported draft schema version. Expected '{CopilotContractConstraints.CurrentSchemaVersion}'.");

            RuleFor(x => x.CurrentDraft.DraftId)
                .NotEmpty().WithMessage("Draft ID is required.");

            RuleFor(x => x.CurrentDraft.Revision)
                .GreaterThanOrEqualTo(1).WithMessage("Draft revision must be at least 1.");

            RuleFor(x => x.CurrentDraft.Metadata)
                .NotNull().WithMessage("Draft metadata is required.");

            When(x => x.CurrentDraft.Metadata is not null, () =>
            {
                RuleFor(x => x.CurrentDraft.Metadata.Name)
                    .NotEmpty().WithMessage("Trip name is required.")
                    .MaximumLength(CopilotContractConstraints.MaxTripNameLength);

                RuleFor(x => x.CurrentDraft.Metadata.EndDate)
                    .GreaterThanOrEqualTo(x => x.CurrentDraft.Metadata.StartDate)
                    .WithMessage("End date cannot be before start date.");
            });

            RuleFor(x => x.CurrentDraft.Stops)
                .NotEmpty().WithMessage("Draft must include at least one stop.")
                .Must(s => s == null || s.Count <= CopilotContractConstraints.MaxStops)
                .WithMessage($"Draft cannot exceed {CopilotContractConstraints.MaxStops} stops.");

            RuleForEach(x => x.CurrentDraft.BudgetAllocations.NonFuelEstimates)
                .ChildRules(est =>
                {
                    est.RuleFor(e => e.Category)
                        .NotEqual(BudgetCategoryType.Fuel)
                        .WithMessage("Fuel must not be included in nonFuelEstimates.");
                    est.RuleFor(e => e.EstimatedAmount)
                        .GreaterThanOrEqualTo(0m);
                })
                .When(x => x.CurrentDraft.BudgetAllocations?.NonFuelEstimates is not null);
        });
    }
}
