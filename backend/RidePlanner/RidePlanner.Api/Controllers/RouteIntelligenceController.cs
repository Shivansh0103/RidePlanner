using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RidePlanner.Application.Features.RouteIntelligence.DTOs;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripElevation;
using RidePlanner.Application.Features.RouteIntelligence.Queries.GetTripWeather;

namespace RidePlanner.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/trips/{tripId:guid}")]
public sealed class RouteIntelligenceController : ControllerBase
{
    private readonly ISender _sender;

    public RouteIntelligenceController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("weather")]
    public async Task<ActionResult<TripWeatherResponse>> GetWeather(
        Guid tripId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetTripWeatherQuery(tripId), cancellationToken);
        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }

    [HttpPost("elevation")]
    public async Task<ActionResult<TripElevationResponse>> GetElevation(
        Guid tripId,
        [FromBody] GetTripElevationRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetTripElevationQuery(tripId, request?.PathPoints),
            cancellationToken);

        if (result is null)
        {
            return NotFound();
        }

        return Ok(result);
    }
}

public sealed record GetTripElevationRequest(
    IReadOnlyList<ElevationPointInput>? PathPoints = null);
