using FluentValidation;
using RidePlanner.Application.Features.Copilot.Services;

namespace RidePlanner.Application.Features.Copilot.Commands.DiscussExpeditionPlan;

public sealed class DiscussExpeditionPlanCommandValidator : AbstractValidator<DiscussExpeditionPlanCommand>
{
    public DiscussExpeditionPlanCommandValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty().WithMessage("Question or message is required.")
            .MinimumLength(CopilotContractConstraints.MinChatMessageLength)
            .MaximumLength(CopilotContractConstraints.MaxChatMessageLength);

        RuleFor(x => x.CurrentPrompt)
            .MaximumLength(CopilotContractConstraints.MaxPromptLength)
            .When(x => x.CurrentPrompt is not null);

        RuleFor(x => x.History)
            .Must(history => history is null || history.Count <= CopilotContractConstraints.MaxChatHistoryMessages)
            .WithMessage($"Chat history cannot exceed {CopilotContractConstraints.MaxChatHistoryMessages} messages.");

        When(x => x.History is not null, () =>
        {
            RuleForEach(x => x.History!).ChildRules(turn =>
            {
                turn.RuleFor(t => t.Role)
                    .NotEmpty()
                    .Must(role => string.Equals(role, "user", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase))
                    .WithMessage("Chat turn role must be 'user' or 'assistant'.");

                turn.RuleFor(t => t.Content)
                    .NotEmpty()
                    .MaximumLength(CopilotContractConstraints.MaxChatHistoryContentLength);
            });
        });

        When(x => x.CurrentDraft is not null, () =>
        {
            RuleFor(x => x.CurrentDraft!.Stops)
                .Must(stops => stops is not null && stops.Count <= CopilotContractConstraints.MaxStops)
                .WithMessage($"Draft context cannot exceed {CopilotContractConstraints.MaxStops} stops.");
        });
    }
}
