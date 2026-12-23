using FluentValidation;
using RidePlanner.Application.Features.Copilot.Services;

namespace RidePlanner.Application.Features.Copilot.Commands.GenerateExpeditionDraft;

public sealed class GenerateExpeditionDraftCommandValidator : AbstractValidator<GenerateExpeditionDraftCommand>
{
    public GenerateExpeditionDraftCommandValidator()
    {
        RuleFor(x => x.Prompt)
            .NotEmpty().WithMessage("Expedition prompt is required.")
            .Must(p => !string.IsNullOrWhiteSpace(p) && p.Trim().Length >= CopilotContractConstraints.MinPromptLength)
            .WithMessage($"Prompt must be at least {CopilotContractConstraints.MinPromptLength} characters.")
            .Must(p => p == null || p.Trim().Length <= CopilotContractConstraints.MaxPromptLength)
            .WithMessage($"Prompt cannot exceed {CopilotContractConstraints.MaxPromptLength} characters.");

        RuleFor(x => x.TargetBudget)
            .GreaterThanOrEqualTo(0m)
            .When(x => x.TargetBudget.HasValue)
            .WithMessage("Target budget cannot be negative.");

        RuleFor(x => x.VehicleMileageKmPerLitre)
            .GreaterThan(0m)
            .LessThanOrEqualTo(200m)
            .When(x => x.VehicleMileageKmPerLitre.HasValue)
            .WithMessage("Vehicle mileage must be positive and not exceed 200 km/L.");

        RuleFor(x => x.FuelPricePerLitre)
            .GreaterThan(0m)
            .When(x => x.FuelPricePerLitre.HasValue)
            .WithMessage("Fuel price must be greater than zero.");
    }
}
