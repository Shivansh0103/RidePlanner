using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RidePlanner.Api.Common;
using RidePlanner.Application.Features.Copilot.Commands.ApplyProposedTripEdits;
using RidePlanner.Application.Features.Copilot.Commands.ApproveExpeditionDraft;
using RidePlanner.Application.Features.Copilot.Commands.DiscussExpeditionPlan;
using RidePlanner.Application.Features.Copilot.Commands.GenerateExpeditionDraft;
using RidePlanner.Application.Features.Copilot.Commands.RefineExpeditionDraft;
using RidePlanner.Application.Features.Copilot.DTOs;
using RidePlanner.Application.Features.Trips.DTOs;
using RidePlanner.Infrastructure.Copilot;

namespace RidePlanner.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/copilot")]
public sealed class CopilotController : ControllerBase
{
    private readonly ISender _sender;
    private readonly CopilotSettings _copilotSettings;

    public CopilotController(
        ISender sender,
        IOptions<CopilotSettings> copilotSettings)
    {
        _sender = sender;
        _copilotSettings = copilotSettings.Value;
    }

    [HttpGet("status")]
    public ActionResult<CopilotStatusResponse> GetStatus()
    {
        return Ok(new CopilotStatusResponse(_copilotSettings.IsGeminiConfiguredAndEnabled));
    }

    [HttpPost("drafts/generate")]
    [EnableRateLimiting(RateLimitPolicies.CopilotGenerate)]
    public async Task<ActionResult<ExpeditionDraftDto>> GenerateDraft(
        [FromBody] GenerateExpeditionDraftRequest request,
        CancellationToken cancellationToken)
    {
        var command = new GenerateExpeditionDraftCommand(
            request.Prompt,
            request.PreferredStartDate,
            request.TargetBudget,
            request.VehicleMileageKmPerLitre,
            request.FuelPricePerLitre);

        var draft = await _sender.Send(command, cancellationToken);
        return Ok(draft);
    }

    [HttpPost("drafts/refine")]
    [EnableRateLimiting(RateLimitPolicies.CopilotRefine)]
    public async Task<ActionResult<ExpeditionDraftDto>> RefineDraft(
        [FromBody] RefineExpeditionDraftRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RefineExpeditionDraftCommand(
            request.CurrentDraft,
            request.Instruction);

        var draft = await _sender.Send(command, cancellationToken);
        return Ok(draft);
    }

    [HttpPost("discuss")]
    [EnableRateLimiting(RateLimitPolicies.CopilotDiscuss)]
    public async Task<ActionResult<DiscussExpeditionResponse>> DiscussPlan(
        [FromBody] DiscussExpeditionRequest request,
        CancellationToken cancellationToken)
    {
        var command = new DiscussExpeditionPlanCommand(
            request.Message,
            request.History,
            request.CurrentDraft,
            request.CurrentPrompt,
            request.TripId);

        var response = await _sender.Send(command, cancellationToken);
        return Ok(response);
    }

    [HttpPost("trips/{tripId:guid}/apply-edits")]
    public async Task<ActionResult<ApplyProposedTripEditsResponse>> ApplyProposedEdits(
        Guid tripId,
        [FromBody] ApplyProposedTripEditsRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ApplyProposedTripEditsCommand(tripId, request.ProposedEdits);
        var response = await _sender.Send(command, cancellationToken);
        return Ok(response);
    }

    [HttpPost("drafts/approve")]
    public async Task<ActionResult<TripResponse>> ApproveDraft(
        [FromBody] ApproveExpeditionDraftRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ApproveExpeditionDraftCommand(
            request.ApprovalRequestId,
            request.Draft);

        var result = await _sender.Send(command, cancellationToken);

        if (!result.Created)
        {
            return Ok(result.Trip);
        }

        return CreatedAtAction(
            nameof(TripsController.GetTrip),
            "Trips",
            new { id = result.Trip.Id },
            result.Trip);
    }
}
